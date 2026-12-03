using ActionConfigAsset = global::ActionSystem.ActionConfigAsset;
// 来源：MonsterHitReactionComponent。保留硬直、动作时长保底和黑板通知，替换动作提交／会话观察。
using Game.Framework;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Monster
{
    public sealed class ActionMonsterHitReactionComponent : MonsterHitReactionComponent, IActionHitReactionReceiver
    {
        public ActorActionBridge Bridge { get; private set; }
        public ActorActionRequest LastRequest { get; private set; }
        private AS.ActionSession _session;
        private bool _isActionPlaying;
        private float _remainingStunTimer;
        private float _maxSafetyTimer;
        private int _sequence;

        public void Bind(ActorActionBridge bridge)
        {
            Unbind();
            Bridge = bridge;
            if (Bridge != null) Bridge.SessionEnded += HandleEnded;
        }

        protected override void OnInterrupted(HitPipelineContext ctx)
        {
            if (ctx.SelectedReactionType == cfg.ZZZ.HitReactionType.None) return;
            StartReaction(ctx.ResolvedHitAction, ctx.SelectedReactionType, ctx.HitStunDuration);
        }

        public ActorActionRequest RequestReaction(ActionConfigAsset action) =>
            StartReaction(action, cfg.ZZZ.HitReactionType.Parried, 0f);


        private ActorActionRequest StartReaction(AS.ActionConfigAsset native, cfg.ZZZ.HitReactionType type, float stunDuration)
        {
            int sequence = ++_sequence;
            _session = null;
            _isActionPlaying = false;
            if (stunDuration <= 0f) stunDuration = _entity.Config?.hitReactionConfig?.GetHitStunDuration(type) ?? 0f;
            _remainingStunTimer = stunDuration;
            // 硬直保底取已准备时间轴的时长，受击时不同步加载资源。
            _maxSafetyTimer = (native?.Timeline?.Duration ?? 0f) + stunDuration;
            if (_hitData != null)
            {
                _hitData.Set(nameof(_hitData.InHitReaction), true);
                _hitData.Set(nameof(_hitData.HitSequenceId), _hitData.HitSequenceId + 1);
                _hitData.Set(nameof(_hitData.HitTriggerTimestamp), Time.frameCount);
                _hitData.Set(nameof(_hitData.ResolvedHitAction), native);
                _hitData.Set(nameof(_hitData.CurrentHitStunDuration), stunDuration);
                _hitData.Set(nameof(_hitData.CurrentReactionType), type);
                NotifyHitTimestampChanged();
            }
            LastRequest = null;
            if (native == null) return null;
            if (Bridge == null)
            {
                GLog.Warning(LogTags.Combat, "[ActionMonsterHitReaction] 受击出口尚未绑定动作桥。");
                return null;
            }
            System.Action<ActorActionRequest> callback = result =>
            {
                if (sequence != _sequence) return;
                _session = result.Session;
                _isActionPlaying = _session != null && (_session.State == AS.ActionSessionState.Playing || _session.State == AS.ActionSessionState.Paused);
            };
            var request = Bridge.RequestAction(native, callback);
            if (sequence != _sequence) return request;
            LastRequest = request;
            // 待裁决期间仍属于本次受击；不能因还没有 CurrentSession 就提前清除硬直。
            if (request.Accepted && !request.Execution.HasValue) _isActionPlaying = true;
            if (!request.Accepted) GLog.Warning(LogTags.Combat, "[ActionMonsterHitReaction] 受击请求拒绝：" + request.Reason);
            return request;
        }

        private void HandleEnded(AS.ActionSession session)
        {
            if (!ReferenceEquals(session, _session)) return;
            _isActionPlaying = false;
            if (session.State != AS.ActionSessionState.Completed) EndHitReaction();
        }

        public override void OnLogicTick(float logicDeltaTime)
        {
            if (_hitData?.InHitReaction != true) return;
            if (_remainingStunTimer > 0f) _remainingStunTimer -= logicDeltaTime;
            if (_maxSafetyTimer > 0f) _maxSafetyTimer -= logicDeltaTime;
            if (_isActionPlaying && _session != null &&
                (!ReferenceEquals(Bridge?.Player?.Controller?.CurrentSession, _session) ||
                 _session.State != AS.ActionSessionState.Playing && _session.State != AS.ActionSessionState.Paused))
                _isActionPlaying = false;
            bool normalExit = !_isActionPlaying && _remainingStunTimer <= 0f;
            bool timeoutExit = _maxSafetyTimer <= 0f;
            if (!normalExit && !timeoutExit) return;
            if (timeoutExit && !normalExit)
                GLog.Warning(LogTags.Combat, $"[ActionMonsterHitReaction] {_entity.name} 受击动作触发原时长保底退出。");
            EndHitReaction();
        }

        private void EndHitReaction()
        {
            _sequence++;
            _session = null;
            _isActionPlaying = false;
            _remainingStunTimer = _maxSafetyTimer = 0f;
            if (_hitData == null) return;
            _hitData.Set(nameof(_hitData.InHitReaction), false);
            _hitData.Set(nameof(_hitData.ResolvedHitAction), (AS.ActionConfigAsset)null);
            _hitData.Set(nameof(_hitData.CurrentHitStunDuration), 0f);
        }

        public void Unbind()
        {
            if (Bridge != null) Bridge.SessionEnded -= HandleEnded;
            Bridge = null;
            LastRequest = null;
            EndHitReaction();
        }
        private void OnDisable() => Unbind();
        private void OnDestroy() => Unbind();
    }
}
