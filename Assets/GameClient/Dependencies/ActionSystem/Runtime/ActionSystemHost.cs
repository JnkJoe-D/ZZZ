using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using ActionSystem.InputSystem;
using ATEditor;
using ATEditor.Runtime;
using UnityEngine;

namespace ActionSystem
{
    /// <summary>一个活动总控拥有一份共享输入源；动作裁决与播放仍属于各 Player。</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("ActionSystem/Action System Host")]
    public sealed class ActionSystemHost : MonoBehaviour
    {
        [SerializeField] private ActionSystemConfig _config;
        [SerializeField] private bool _initializeOnStart = true;

        private static ActionSystemHost _current;
        private readonly List<ActionSystemPlayer> _players = new();
        private readonly Dictionary<ActionConfigAsset, ActionTimeline> _preparedActions = new(ActionDependencyCollector.ReferenceComparer);
        private TimelinePreparationSession _preparationSession;
        private bool _switchingBindings;
        private bool _shuttingDown;
        private int _session;
        private static event Action<ActionSystemHost> Available;

        public static ActionSystemHost Current => _current;
        public bool IsInitialized { get; private set; }
        public ActionSystemConfig Config { get; private set; }
        public InputBindingAsset ActiveInputBindings { get; private set; }

        // Player 借用此来源，不拥有其启停与释放；不向业务暴露原生输入对象。
        internal IActionInputSource InputSource { get; private set; }
        public event Action<InputBindingAsset> InputBindingsChanged;

        // 仅校验重复初始化参数；实际加载与缓存由 ATEditor 准备会话持有。
        internal IAssetLoader RequestedAssetLoader { get; private set; }

        private async void Start()
        {
            if (!_initializeOnStart || IsInitialized) return;
            try { await InitializeAsync(_config); }
            catch (Exception error) { Debug.LogException(error, this); }
        }

        /// <summary>创建共享输入源；相同配置重复初始化不会重复采集。入口在 Unity 主线程调用。</summary>
        public Task InitializeAsync(ActionSystemConfig config, IAssetLoader assetLoader = null)
        {
            if (_shuttingDown) throw new InvalidOperationException("总控正在关闭，请在关闭完成后重新初始化。");
            if (!isActiveAndEnabled) throw new InvalidOperationException("请先启用 ActionSystemHost。");
            if (config == null) throw new ArgumentNullException(nameof(config));
            if (IsInitialized)
            {
                if (Config != config || assetLoader != null && !ReferenceEquals(assetLoader, RequestedAssetLoader))
                    throw new InvalidOperationException("总控已初始化；更换系统配置或资源加载器前请先 Shutdown。");
                return Task.CompletedTask;
            }
            if (_current != null && _current != this)
                throw new InvalidOperationException("只允许一个活动的 ActionSystemHost。");

            var bindings = config.DefaultInputBindings;
            if (bindings == null) throw new InvalidOperationException("系统配置未指定默认输入绑定集。");
            var source = new InputActionAdapter(bindings, startEnabled: false);
            TimelinePreparationSession preparation = null;
            try
            {
                preparation = ActionSystemContext.BeginPreparationSession(assetLoader);
                source.SetEnabled(true);
            }
            catch
            {
                try { source.Dispose(); }
                finally { preparation?.Dispose(); }
                throw;
            }

            _config = config;
            Config = config;
            ActiveInputBindings = bindings;
            InputSource = source;
            _preparationSession = preparation;
            RequestedAssetLoader = assetLoader;
            IsInitialized = true;
            _current = this;
            unchecked { ++_session; }
            Available?.Invoke(this);
            return Task.CompletedTask;
        }

        /// <summary>收集入口的全部静态可达动作；资源缓存与并发合并由 ATEditor 负责。</summary>
        public async Task PreloadAsync(params ActionConfigAsset[] roots)
        {
            if (!IsInitialized) throw new InvalidOperationException("请先初始化 ActionSystemHost。");
            int session = _session;
            var preparation = _preparationSession;
            var actions = ActionDependencyCollector.Collect(roots);
            var sources = new ActionTimeline[actions.Count];
            var tasks = new Task<ActionTimeline>[actions.Count];
            for (int i = 0; i < actions.Count; i++)
            {
                sources[i] = actions[i].Timeline;
                if (sources[i] == null)
                    throw new InvalidOperationException("可达动作缺少 SO 时间轴：" + actions[i].name);
            }
            for (int i = 0; i < sources.Length; i++) tasks[i] = preparation.PrepareAsync(sources[i]);
            await Task.WhenAll(tasks);
            if (!IsCurrentSession(session) || !ReferenceEquals(_preparationSession, preparation))
                throw new OperationCanceledException("动作预加载所属总控会话已结束。");
            for (int i = 0; i < actions.Count; i++) _preparedActions[actions[i]] = sources[i];
        }

        internal ActionTimeline ResolvePreparedTimeline(ActionConfigAsset action)
        {
            if (!IsInitialized || action == null || _preparationSession == null ||
                _preparationSession.IsDisposed || !_preparedActions.TryGetValue(action, out var source) ||
                !ReferenceEquals(action.Timeline, source)) return null;
            return _preparationSession.TryGetPrepared(source, out var prepared) ? prepared : null;
        }

        internal bool IsCurrentSession(int session) => IsInitialized && _session == session;

        internal static async Task<(ActionSystemHost Host, int Session)> WaitForCurrentAsync(CancellationToken cancellation)
        {
            cancellation.ThrowIfCancellationRequested();
            if (_current != null && _current.IsInitialized) return (_current, _current._session);
            var ready = new TaskCompletionSource<(ActionSystemHost, int)>();
            void OnAvailable(ActionSystemHost host) => ready.TrySetResult((host, host._session));
            Available += OnAvailable;
            try
            {
                using (cancellation.Register(() => ready.TrySetCanceled()))
                    return await ready.Task;
            }
            finally { Available -= OnAvailable; }
        }

        internal void RegisterPlayer(ActionSystemPlayer player)
        {
            if (!IsInitialized || _switchingBindings)
                throw new InvalidOperationException("请在总控初始化完成且未切换输入集时注册 Player。");
            if (player == null) throw new ArgumentNullException(nameof(player));
            if (!_players.Contains(player)) _players.Add(player);
        }

        internal void UnregisterPlayer(ActionSystemPlayer player) => _players.Remove(player);

        private void NotifyPlayers(Action<ActionSystemPlayer> notify)
        {
            // 断连可能通过请求取消回调销毁／注销对象，使用本次通知的快照。
            foreach (var player in _players.ToArray())
            {
                if (player == null) continue;
                try { notify(player); }
                catch (Exception error) { Debug.LogException(error, player); }
            }
        }

        /// <summary>验证新来源后再切换；验证失败不触碰当前来源，也不写回系统配置。</summary>
        public void SwitchInputBindings(InputBindingAsset bindings)
        {
            if (!IsInitialized) throw new InvalidOperationException("请先初始化 ActionSystemHost。");
            if (_switchingBindings) throw new InvalidOperationException("输入绑定集正在切换中。");
            if (bindings == null) throw new ArgumentNullException(nameof(bindings));
            if (bindings == ActiveInputBindings) return;

            // 构造会校验全部映射，但不启用新 Action，避免验证期间重复采集。
            var replacement = new InputActionAdapter(bindings, startEnabled: false);
            var previousSource = InputSource;
            var previousBindings = ActiveInputBindings;
            _switchingBindings = true;
            try
            {
                try
                {
                    NotifyPlayers(player => player.DisconnectInput(this));
                    // 取消请求的回调可以关闭总控，旧切换不得重新启动输入来源。
                    if (!IsInitialized || !ReferenceEquals(InputSource, previousSource)) return;
                    previousSource.SetEnabled(false);
                    replacement.SetEnabled(true);
                }
                catch
                {
                    // 激活失败时恢复原来源，并让借用者重新接入原方案。
                    replacement.SetEnabled(false);
                    if (IsInitialized && ReferenceEquals(InputSource, previousSource))
                    {
                        previousSource.SetEnabled(true);
                        NotifyPlayers(player => player.ConnectInput(this));
                        if (IsInitialized && ReferenceEquals(InputSource, previousSource))
                            InputBindingsChanged?.Invoke(previousBindings);
                    }
                    throw;
                }
                InputSource = replacement;
                ActiveInputBindings = bindings;
                try { previousSource.Dispose(); }
                finally
                {
                    NotifyPlayers(player => player.ConnectInput(this));
                    if (IsInitialized && ReferenceEquals(InputSource, replacement))
                        InputBindingsChanged?.Invoke(bindings);
                }
            }
            finally
            {
                if (!ReferenceEquals(InputSource, replacement)) replacement.Dispose();
                _switchingBindings = false;
            }
        }

        /// <summary>结束共享输入会话；不释放调用方提供的资源加载器。</summary>
        public void Shutdown()
        {
            if (!IsInitialized) return;
            _shuttingDown = true;
            IsInitialized = false;
            unchecked { ++_session; }
            if (_current == this) _current = null;
            var source = InputSource;
            var preparation = _preparationSession;
            _preparationSession = null;
            _preparedActions.Clear();
            try { NotifyPlayers(player => player.OnHostShutdown(this)); }
            finally
            {
                _players.Clear();
                InputSource = null;
                ActiveInputBindings = null;
                Config = null;
                RequestedAssetLoader = null;
                try
                {
                    try { source.Dispose(); }
                    finally { preparation?.Dispose(); }
                }
                finally
                {
                    try { InputBindingsChanged?.Invoke(null); }
                    finally { _shuttingDown = false; }
                }
            }
        }

        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();
    }
}
