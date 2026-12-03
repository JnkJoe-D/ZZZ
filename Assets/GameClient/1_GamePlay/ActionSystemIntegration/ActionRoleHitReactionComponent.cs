// 复制适配 RoleHitReactionComponent：保留原管线钩子，只替换动作请求出口。
using Game.Framework;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration
{
    public sealed class ActionRoleHitReactionComponent : RoleHitReactionComponent, IActionHitReactionReceiver
    {
        private ActorActionBridge _bridge;
        private AS.ActionSession _session;
        public ActorActionBridge Bridge => _bridge;
        public ActorActionRequest LastRequest { get; private set; }

        public void Bind(ActorActionBridge bridge)
        {
            Unbind();
            _bridge = bridge;
            if (_bridge != null) _bridge.SessionEnded += HandleEnded;
        }

        protected override void OnInterrupted(HitPipelineContext ctx)
        {
            RequestReaction(ctx.ResolvedHitAction);
        }

        public ActorActionRequest RequestReaction(AS.ActionConfigAsset action)
        {
            if (_bridge == null) return null;
            var request = _bridge.RequestAction(action, OnExecuted);
            LastRequest = request;
            if (!request.Accepted) GLog.Warning(LogTags.Combat, "[ActionHitReaction] 原生受击请求拒绝：" + request.Reason);
            return request;
        }


        private void OnExecuted(ActorActionRequest request)
        {
            var result = request.Execution.Value;
            if (result.Status != AS.ActionExecutionStatus.Started)
            {
                GLog.Warning(LogTags.Combat, $"[ActionHitReaction] 请求 {request.RequestId} 未启动：{result.Status} {request.Reason}");
                return;
            }
            var session = request.Session;
            // 首帧回调可能已经结束或替换目标；不能把接收成功当成仍在受击。
            if (session.State != AS.ActionSessionState.Playing && session.State != AS.ActionSessionState.Paused) return;
            _session = session;
            _hitData?.Set(nameof(HitReactionRuntimeData.InHitReaction), true);
            _hitData?.Set(nameof(HitReactionRuntimeData.HitTriggerTimestamp), Time.frameCount);
            _hitData?.Set(nameof(HitReactionRuntimeData.ResolvedHitAction), request.Target);
        }

        private void HandleEnded(AS.ActionSession session)
        {
            if (!ReferenceEquals(session, _session)) return;
            ClearSession();
        }

        private void ClearSession()
        {
            if (_session == null) return;
            _session = null;
            _hitData?.Set(nameof(HitReactionRuntimeData.InHitReaction), false);
            _hitData?.Set(nameof(HitReactionRuntimeData.ResolvedHitAction), (AS.ActionConfigAsset)null);
        }

        public void Unbind()
        {
            if (_bridge != null) _bridge.SessionEnded -= HandleEnded;
            _bridge = null;
            LastRequest = null;
            ClearSession();
        }

        private void OnDisable() => Unbind();
        private void OnDestroy() => Unbind();
    }
}
