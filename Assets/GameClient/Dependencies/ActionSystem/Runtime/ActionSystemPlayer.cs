using System;
using System.Threading;
using System.Threading.Tasks;
using ATEditor;
using UnityEngine;

namespace ActionSystem
{
    public enum ActionSystemUpdateMode { UnityUpdate, External }

    /// <summary>默认组合入口；拥有 Controller 与输入连接，不包含角色移动、战斗或相机逻辑。</summary>
    [DisallowMultipleComponent]
    [AddComponentMenu("ActionSystem/Action System Player")]
    public sealed class ActionSystemPlayer : MonoBehaviour
    {
        [SerializeField] private ActionDirector _director;
        [SerializeField] private ActionConfigAsset _defaultAction;
        [Tooltip("关闭后由业务显式调用 InitializeAsync，重新启用组件时也不自动装配。")]
        [SerializeField] private bool _initializeOnStart = true;
        [Tooltip("初始化时是否响应总控输入；默认关闭，不影响根动作播放。运行时通过 InputEnabled 切换。")]
        [SerializeField] private bool _inputEnabled;
        [Tooltip("UnityUpdate 使用 Time.deltaTime；External 仅由外部 Tick 推进。")]
        [SerializeField] private ActionSystemUpdateMode _updateMode;

        private ActionController _controller;
        private ActionInputRuntime _inputRuntime;
        private ActionSystemHost _host;
        private IServiceProvider _services;
        private Func<Type, GameObject, object> _timelineServiceProvider;
        private Task _initializationTask;
        private CancellationTokenSource _initializationCancellation;
        private int _generation;
        private bool _shuttingDown;
        private ActionDirector _managedDirector;
        private bool _hasStarted;
        private bool _initializePending;

        public ActionController Controller => _controller;
        public ActionInputRuntime InputRuntime => _inputRuntime;
        /// <summary>只切换本 Player 的接收；关闭会清除旧状态与请求，不停止当前动作。</summary>
        public bool InputEnabled
        {
            get => _inputEnabled;
            set
            {
                _inputEnabled = value;
                _inputRuntime?.SetEnabled(value);
            }
        }
        /// <summary>首次连接、输入集切换及释放后通知；null 表示旧连接已失效。</summary>
        public event Action<ActionInputRuntime> InputRuntimeChanged;
        public bool IsInitialized { get; private set; }
        public ActionSystemUpdateMode UpdateMode { get => _updateMode; set => _updateMode = value; }

        private void Reset() => _director = GetComponent<ActionDirector>();

        private void OnEnable() => _initializePending = _initializeOnStart;

        private void Start()
        {
            _hasStarted = true;
            BeginAutomaticInitialization();
        }

        /// <summary>等待总控、装配播放与输入；根动作成功开始后完成。入口在 Unity 主线程调用。</summary>
        public Task InitializeAsync(ActionConfigAsset rootAction, ActionPlayerInitializationOptions options = null)
        {
            if (_shuttingDown) throw new InvalidOperationException("Player 正在关闭，请在关闭完成后重新初始化。");
            if (!isActiveAndEnabled) throw new InvalidOperationException("请先启用 ActionSystemPlayer。");
            if (rootAction == null || rootAction.Timeline == null)
                throw new ArgumentException("请提供有效的根动作及其时间轴。", nameof(rootAction));
            if (IsInitialized || _initializationTask != null && !_initializationTask.IsCompleted)
            {
                if (rootAction != _defaultAction || options != null)
                    throw new InvalidOperationException("Player 已初始化或正在初始化；更换根动作或选项前请先 Shutdown。");
                return _initializationTask ?? Task.CompletedTask;
            }

            _initializePending = false;
            _defaultAction = rootAction;
            _services = options?.Services;
            _timelineServiceProvider = options?.TimelineServiceProvider;
            if (options != null)
            {
                _updateMode = options.UpdateMode;
                _inputEnabled = options.InputEnabled;
            }
            var cancellation = new CancellationTokenSource();
            _initializationCancellation = cancellation;
            int generation = unchecked(++_generation);
            // 先发布任务，开始通知中的重复调用才能复用，避免同步完成时重入装配。
            var completion = new TaskCompletionSource<bool>();
            _initializationTask = completion.Task;
            _ = InitializeCoreAsync(rootAction, generation, cancellation, completion);
            return completion.Task;
        }

        private async Task InitializeCoreAsync(ActionConfigAsset rootAction, int generation,
            CancellationTokenSource cancellation, TaskCompletionSource<bool> completion)
        {
            try
            {
                var ready = await ActionSystemHost.WaitForCurrentAsync(cancellation.Token);
                EnsureInitializationActive(generation, cancellation.Token, ready.Host, ready.Session);
                _host = ready.Host;
                _host.RegisterPlayer(this);

                await WaitForPreparationAsync(ready.Host.PreloadAsync(rootAction), cancellation.Token);
                EnsureInitializationActive(generation, cancellation.Token, ready.Host, ready.Session);
                ConfigureDirector();
                EnsureInitializationActive(generation, cancellation.Token, ready.Host, ready.Session);
                var playback = new ATEditorPlaybackAdapter(_director, _timelineServiceProvider,
                    ready.Host.ResolvePreparedTimeline);
                ActionController controller;
                try { controller = new ActionController(playback, _services) { DefaultAction = rootAction }; }
                catch { playback.Dispose(); throw; }
                _controller = controller;
                controller.SetPresentationTimeScale(_updateMode == ActionSystemUpdateMode.UnityUpdate ? Time.timeScale : 1f);
                ConnectInput(ready.Host);
                EnsureInitializationActive(generation, cancellation.Token, ready.Host, ready.Session);
                var session = controller.ForcePlay(rootAction);
                EnsureInitializationActive(generation, cancellation.Token, ready.Host, ready.Session);
                if (controller.IsDisposed || session == null || session.PlaybackId == 0 ||
                    session.State == ActionSessionState.Rejected || session.State == ActionSessionState.Failed)
                    throw new InvalidOperationException("根动作启动失败，请检查动作资产和时间轴服务。", session?.Error);
                IsInitialized = true;
                completion.TrySetResult(true);
            }
            catch (Exception error)
            {
                Exception failure = error;
                // 旧初始化完成得再晚，也不能关闭重试后新建的会话。
                if (_generation == generation)
                {
                    try { Shutdown(); }
                    catch (Exception cleanupError) { failure = new AggregateException(error, cleanupError); }
                }
                if (failure is OperationCanceledException) completion.TrySetCanceled();
                else completion.TrySetException(failure);
            }
            finally
            {
                if (ReferenceEquals(_initializationCancellation, cancellation)) _initializationCancellation = null;
                cancellation.Dispose();
            }
        }

        private static async Task WaitForPreparationAsync(Task preparation, CancellationToken cancellation)
        {
            var completion = new TaskCompletionSource<bool>();
            async Task CompleteWaitAsync()
            {
                try { await preparation; completion.TrySetResult(true); }
                catch (OperationCanceledException) { completion.TrySetCanceled(); }
                catch (Exception error) { completion.TrySetException(error); }
            }
            using (cancellation.Register(() => completion.TrySetCanceled()))
            {
                // 只取消本 Player 的等待；共享准备仍继续，也会观察它迟到的失败结果。
                _ = CompleteWaitAsync();
                await completion.Task;
            }
        }

        private void EnsureInitializationActive(int generation, CancellationToken cancellation,
            ActionSystemHost host, int session)
        {
            cancellation.ThrowIfCancellationRequested();
            if (this == null || !isActiveAndEnabled || _generation != generation ||
                host == null || !host.IsCurrentSession(session))
                throw new OperationCanceledException("Player 或总控会话已结束。", cancellation);
        }

        private void ConfigureDirector()
        {
            if (_director == null) _director = GetComponent<ActionDirector>();
            if (_director == null) _director = gameObject.AddComponent<ActionDirector>();
            _managedDirector = _director;
            _director.PlayOnEnable = false;
            _director.enabled = true;
            // Player 独占此 Director；接管其独立播放，之后只通过 Controller 推进。
            _director.Stop();
        }

        private void ReleaseDirector()
        {
            var director = _managedDirector;
            _managedDirector = null;
            if (director == null) return;
            // 仍保留组件供下次初始化复用；禁止脱离 Player 后独立自动播放。
            director.enabled = false;
        }

        private void Update()
        {
            if (_hasStarted) BeginAutomaticInitialization();
            if (!IsInitialized || _updateMode != ActionSystemUpdateMode.UnityUpdate) return;
            _controller.SetPresentationTimeScale(Time.timeScale);
            _controller.Tick(Time.deltaTime);
        }

        /// <summary>External 模式专用；dt 已属于调用方逻辑时间，倍率只同步表现，不再乘到 dt。</summary>
        public void Tick(float deltaTime, float presentationTimeScale = 1f)
        {
            if (_updateMode != ActionSystemUpdateMode.External)
                throw new InvalidOperationException("外部 Tick 要求选择 External 驱动方式，避免同帧双驱动。");
            if (!isActiveAndEnabled) return;
            BeginAutomaticInitialization();
            if (!IsInitialized) return;
            _controller.SetPresentationTimeScale(presentationTimeScale);
            _controller.Tick(deltaTime);
        }

        private void OnDisable() => Shutdown();
        private void OnDestroy() => Shutdown();

        private void BeginAutomaticInitialization()
        {
            if (!_initializePending || _defaultAction == null) return;
            _initializePending = false;
            _ = InitializeAutomaticallyAsync();
        }

        private async Task InitializeAutomaticallyAsync()
        {
            try
            {
                await InitializeAsync(_defaultAction, new ActionPlayerInitializationOptions
                {
                    Services = _services,
                    TimelineServiceProvider = _timelineServiceProvider,
                    UpdateMode = _updateMode,
                    InputEnabled = _inputEnabled
                });
            }
            catch (OperationCanceledException) { }
            catch (Exception error) { Debug.LogException(error, this); }
        }

        internal void ConnectInput(ActionSystemHost host)
        {
            if (_host != host || _controller == null || !host.IsInitialized) return;
            var input = new ActionInputRuntime(_controller, host.ActiveInputBindings,
                host.InputSource, ownsSource: false, startEnabled: false);
            _inputRuntime = input;
            try { input.SetEnabled(_inputEnabled); }
            catch { _inputRuntime = null; input.Dispose(); throw; }
            InputRuntimeChanged?.Invoke(input);
        }

        internal void DisconnectInput(ActionSystemHost host)
        {
            if (_host != host) return;
            var input = _inputRuntime;
            _inputRuntime = null;
            if (input == null) return;
            try { input.Dispose(); }
            finally { InputRuntimeChanged?.Invoke(null); }
        }

        internal void OnHostShutdown(ActionSystemHost host)
        {
            if (_host == host) Shutdown();
        }

        public void Shutdown()
        {
            if (_shuttingDown) return;
            _shuttingDown = true;
            unchecked { ++_generation; }
            IsInitialized = false;
            _initializePending = false;
            var cancellation = _initializationCancellation;
            _initializationCancellation = null;
            _initializationTask = null;
            var host = _host;
            _host = null;
            if (host != null) host.UnregisterPlayer(this);
            var input = _inputRuntime;
            var controller = _controller;
            _inputRuntime = null;
            _controller = null;
            try
            {
                cancellation?.Cancel();
                input?.Dispose();
            }
            finally
            {
                try { controller?.Dispose(); }
                finally
                {
                    try
                    {
                        ReleaseDirector();
                        if (input != null) InputRuntimeChanged?.Invoke(null);
                    }
                    finally { _shuttingDown = false; }
                }
            }
        }
    }
}
