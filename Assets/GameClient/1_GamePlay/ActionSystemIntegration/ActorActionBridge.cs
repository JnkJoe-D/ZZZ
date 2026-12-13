using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    /// <summary>一次外部请求的接收与执行结果；会话状态继续由独立 Session 表达。</summary>
    public sealed class ActorActionRequest
    {
        public AS.ActionConfigAsset Target { get; internal set; }
        public long RequestId { get; internal set; }
        public bool Accepted { get; internal set; }
        public string Reason { get; internal set; }
        public AS.ActionExecutionResult? Execution { get; internal set; }
        public AS.ActionSession Session => Execution?.Session;
    }

    /// <summary>每实体的动作提交与回执观察；直接提交ActionSystem动作，不拥有播放或资源缓存。</summary>
    public sealed class ActorActionBridge : IDisposable
    {
        private readonly CharacterEntity _actor;
        private readonly AS.ActionSystemPlayer _player;
        private readonly Dictionary<long, (ActorActionRequest Request, Action<ActorActionRequest> Callback)> _pending = new();
        private AS.ActionController _controller;
        private AS.ActionSystemHost _preparedHost;
        private readonly ILifecycleComponent _lifecycle;
        private bool _disposed;
        private readonly HashSet<AS.ActionConfigAsset> _preparedActions = new();

        public AS.ActionSystemPlayer Player => _player;
        public bool IsReady => !_disposed && _actor != null && _actor.gameObject.activeInHierarchy &&
            _lifecycle?.IsDead != true && _player != null && _player.IsInitialized && ReferenceEquals(_player.Controller, _controller) &&
            _controller != null && !_controller.IsDisposed && _preparedHost != null &&
            _preparedHost.IsInitialized && AS.ActionSystemHost.Current == _preparedHost;
        public event Action<AS.ActionSession> SessionEnded;

        public ActorActionBridge(CharacterEntity actor, AS.ActionSystemPlayer player)
        {
            if (actor == null) throw new ArgumentNullException(nameof(actor));
            if (player == null || player.gameObject != actor.gameObject)
                throw new ArgumentException("动作桥与 Player 必须属于同一实体。", nameof(player));
            _actor = actor;
            _player = player;
            _lifecycle = actor.LifecycleComponent;
            if (_lifecycle != null) _lifecycle.OnDied += HandleDeath;
        }

        /// <summary>在初始化 Player 前，把全部外部入口交给既有总控准备。</summary>

        public async Task PrepareAsync(AS.ActionSystemHost host, IEnumerable<AS.ActionConfigAsset> externalActions)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(ActorActionBridge));
            if (host == null || !host.IsInitialized) throw new InvalidOperationException("动作桥需要已初始化的总控。");
            if (externalActions == null) throw new ArgumentNullException(nameof(externalActions));
            var targets = new HashSet<AS.ActionConfigAsset>();
            foreach (var action in externalActions) if (action != null) targets.Add(action);
            var roots = new AS.ActionConfigAsset[targets.Count]; targets.CopyTo(roots);
            await host.PreloadAsync(roots);
            if (_disposed || _actor == null || !_actor.gameObject.activeInHierarchy ||
                _lifecycle?.IsDead == true || _player == null || !host.IsInitialized)
                throw new OperationCanceledException("动作桥准备所属实例已退出。");
            _preparedActions.Clear();
            foreach (var action in AS.ActionDependencyCollector.Collect(roots)) _preparedActions.Add(action);
            _preparedHost = host;
        }

        /// <summary>Player 初始化完成后绑定本次 Controller；重建时释放旧桥并重新装配。</summary>
        public void Connect()
        {
            if (_disposed || _preparedHost == null || !_player.IsInitialized || _lifecycle?.IsDead == true)
                throw new InvalidOperationException("请先完成外部入口准备和 Player 初始化。");
            if (_controller != null) throw new InvalidOperationException("动作桥已连接。");
            _controller = _player.Controller;
            _controller.RequestExecuted += HandleExecuted;
            _controller.Completed += HandleEnded;
            _controller.Interrupted += HandleEnded;
            _controller.Failed += HandleEnded;
        }



        public bool CanRequest(AS.ActionConfigAsset target, out string reason)
        {
            if (!IsReady) { reason = "外部动作桥尚未就绪或 Player 会话已结束。"; return false; }
            if (target == null || target.Timeline == null || !_preparedActions.Contains(target))
            { reason = "目标动作为空、时间轴缺失或未预加载。"; return false; }
            reason = null; return true;
        }

        public ActorActionRequest RequestAction(AS.ActionConfigAsset target, Action<ActorActionRequest> executed = null,
            float startTime = 0f)
        {
            var request = new ActorActionRequest { Target = target };
            if (!CanRequest(target, out string reason)) { request.Reason = reason; return request; }
            return Observe(request, controller => controller.RequestAction(target, startTime > 0f ? startTime : (float?)null), executed);
        }

        /// <summary>回调可在本函数返回前发生；只依据请求 ID 关联，不依赖最近播放或动作 ID。</summary>

        /// <summary>队伍事件使用同一请求观察链，保留 Immediate／Deferred 与会话结果。</summary>
        public ActorActionRequest SignalEvent(AS.EventDefinition definition, float? startTime = null,
            Action<ActorActionRequest> executed = null)
        {
            var request = new ActorActionRequest();
            if (!IsReady || definition == null)
            { request.Reason = "动作桥尚未就绪或缺少事件定义。"; return request; }
            return Observe(request, controller => controller.SignalEvent(definition, startTime), executed);
        }

        private ActorActionRequest Observe(ActorActionRequest request, Func<AS.ActionController, AS.ActionSubmission> submit,
            Action<ActorActionRequest> executed)
        {
            // Immediate 的通知早于提交返回；先收集，再按返回的 ID 精确关联。
            var controller = _controller;
            var synchronous = new List<AS.ActionExecutionResult>();
            void Capture(AS.ActionExecutionResult result) => synchronous.Add(result);
            controller.RequestExecuted += Capture;
            AS.ActionSubmission submission;
            // 业务入口只有正数覆盖过渡表；未提供及 0 保留原配置。
            try { submission = submit(controller); }
            finally { controller.RequestExecuted -= Capture; }
            request.RequestId = submission.RequestId;
            request.Accepted = submission.Accepted;
            request.Reason = submission.Reason;
            if (_disposed) { request.Reason = "动作桥已释放，停止观察此请求。"; return request; }
            if (!submission.Accepted) return request;
            foreach (var result in synchronous)
            {
                if (result.Request.RequestId != submission.RequestId) continue;
                ApplyResult(request, executed, result);
                return request;
            }
            _pending.Add(submission.RequestId, (request, executed));
            return request;
        }

        private void HandleExecuted(AS.ActionExecutionResult result)
        {
            // 路由检查、预输入和准备播放都可能失败。仅在动作确实启动后记一次。
            if (result.Status == AS.ActionExecutionStatus.Started && _actor is RoleEntity role &&
                SkillCostOperation.IsEvadePress(result.Request.Kind, result.Request.Input))
                role.DataModule.Get<EvadeRuntimeData>().RecordEvade(role.Config);

            if (!_pending.TryGetValue(result.Request.RequestId, out var pending)) return;
            _pending.Remove(result.Request.RequestId);
            ApplyResult(pending.Request, pending.Callback, result);
        }

        private static void ApplyResult(ActorActionRequest request, Action<ActorActionRequest> callback,
            AS.ActionExecutionResult result)
        {
            request.Execution = result;
            request.Target ??= result.Session?.Action;
            request.Reason = result.Reason;
            callback?.Invoke(request);
        }

        private void HandleEnded(AS.ActionSession session) => SessionEnded?.Invoke(session);

        public AS.ActionSession ReturnToRoot()
        {
            if (!IsReady) throw new InvalidOperationException("动作桥尚未就绪或实体已死亡，不能回根动作。");
            return _controller.PlayDefaultAction();
        }

        private void HandleDeath(CharacterEntity actor)
        {
            if (_disposed || _player == null) return;
            _player.InputEnabled = false;
            if (_controller != null && ReferenceEquals(_player.Controller, _controller)) _controller.Stop();
            else _player.Shutdown(); // 初始化期间死亡，取消迟到的根动作启动。
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            if (_lifecycle != null) _lifecycle.OnDied -= HandleDeath;
            if (_controller != null)
            {
                _controller.RequestExecuted -= HandleExecuted;
                _controller.Completed -= HandleEnded;
                _controller.Interrupted -= HandleEnded;
                _controller.Failed -= HandleEnded;
            }
            foreach (var pending in _pending.Values) pending.Request.Reason = "动作桥已释放，停止观察此请求。";
            _pending.Clear();
            _controller = null;
            _preparedHost = null;
            _preparedActions.Clear();
            SessionEnded = null;
        }
    }
}
