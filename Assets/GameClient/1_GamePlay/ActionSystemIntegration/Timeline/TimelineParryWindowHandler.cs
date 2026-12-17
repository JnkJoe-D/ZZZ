// 复制来源：ATAdapters/Service/ATParryWindowHandler.cs；仅适配新路由事件、播放归属与本实例清理。
using System;
using System.Collections.Generic;
using Game.Framework;
using UnityEngine;
using ATEditor;
using cfg.ZZZ;
using Game.GamePlay.ActionSystemIntegration.Generated;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>
    /// 统一招架防御窗口适配器：
    /// 驱动时间轴 ParryWindowClip 生命周期 (IParryWindowHandler)
    /// 并处理命中流水线拼刀反制 (IParryClashHandler)。
    /// </summary>
    [AS.InputAccessDependency(typeof(InputAccess), "ParryAid")]
    public class TimelineParryWindowHandler : IParryWindowHandler, IParryClashHandler, IDisposable
    {
        private readonly CharacterEntity _entity;
        private readonly AS.ActionSystemPlayer _player;
        private bool _disposed;
        private ParryClashContract _currentContract;
        private readonly HashSet<ParryWindowClip> _activeWindows = new();
        private ParryWindowClip _currentClip;

        public TimelineParryWindowHandler(CharacterEntity entity, AS.ActionSystemPlayer player)
        {
            _entity = entity != null ? entity : throw new ArgumentNullException(nameof(entity));
            _player = player != null ? player : throw new ArgumentNullException(nameof(player));
            if (entity.gameObject != player.gameObject)
                throw new ArgumentException("招架服务必须与 Player 属于同一对象。", nameof(player));
            InitParryData();
        }

        private void InitParryData()
        {
            if (_entity?.DataModule != null)
            {
                var parryData = _entity.DataModule.Get<ParryRuntimeData>();
                if (parryData != null)
                {
                    parryData.Set(nameof(parryData.ClashHandler), (IParryClashHandler)this);
                }
            }
        }

        #region IParryWindowHandler (Unified Parry Window Lifecycle)

        /// <summary>
        /// 招架防御有效窗口进入 (ParryWindowClip 进入)
        /// </summary>
        public void OnParryWindowEnter(ParryWindowClip clip)
        {
            if (_disposed || clip == null || !TryGetParryAid(out _)) return;

            bool isFirst = _activeWindows.Count == 0;
            _activeWindows.Add(clip);
            _currentClip = clip;

            if (isFirst)
            {
                SetIsParrying(true);
                EnsureClashContract();
                GLog.Info(LogTags.Combat, $"[TimelineParryWindowHandler] 实体 {_entity?.name} 开启招架防御窗口: {clip.clipName}, 时长: {clip.Duration}s");
            }
        }

        /// <summary>
        /// 招架防御有效窗口离开 (ParryWindowClip 退出)
        /// </summary>
        public void OnParryWindowExit(ParryWindowClip clip, bool isInterrupted)
        {
            if (_disposed || clip == null || !_activeWindows.Remove(clip)) return;

            if (_activeWindows.Count == 0)
            {
                SetIsParrying(false);
                _currentClip = null;
                CleanContracts();
                GLog.Info(LogTags.Combat, $"[TimelineParryWindowHandler] 实体 {_entity?.name} 退出招架防御窗口 (被打断: {isInterrupted})");
            }
        }

        #endregion

        #region IParryClashHandler (Combat Pipeline Interaction)

        /// <summary>
        /// 战斗流水线 (ParryPipe) 捕获到命中时的入口。
        /// 严格遵循绝区零招架物理与视听时序：
        /// 1. 玩家进入招架成功动作（切入架刀/格挡姿态）；
        /// 2. 攻守双方同时进入顿帧（攻击者在挥刀攻击帧定格，玩家在格挡架刀姿态定格，怪物尚未被打断）；
        /// 3. 等双方顿帧结束后，触发回调：怪物的本次攻击才被打断并播放打断受击动作（若之前裁决为被打断）。
        /// </summary>
        public void OnHitCaptured(ParryClashContext ctx)
        {
            if (_disposed) return;
            if (ctx == null)
            {
                GLog.Warning(LogTags.Combat, "[TimelineParryWindowHandler] OnHitCaptured 收到空的 clashContext，忽略");
                return;
            }

            if (!CanHandleAttacker(ctx.Attacker, ctx.PrecomputedData) || !TryGetParryAid(out var signal)) return;
            var attackerPlayer = ctx.Attacker.GetComponent<AS.ActionSystemPlayer>();
            var attackerController = attackerPlayer?.Controller;
            // 1. 通过当前连接的生成访问器发出项目事件；是否立即切招仍由原路由配置决定。
            var controller = _player.Controller;
            var submission = controller.SignalEvent(signal);
            if (!submission.Accepted)
                GLog.Warning(LogTags.Combat, $"[TimelineParryWindowHandler] 招架成功事件未被路由接收：{submission.Reason}");

            // 2. 根据轻重招架读取配置的反制效果与顿帧时长
            var parryWeight = ctx.Marker != null ? ctx.Marker.ParryWeight : ParryWeight.Heavy;
            var parryEntry = (_entity as RoleEntity)?.Config?.AssistConfig?.GetParryEntry(parryWeight);
            if(parryEntry == null)
            {
                GLog.Warning(LogTags.Combat, $"[TimelineParryWindowHandler] 实体 {_entity?.name} 的招架配置中未找到 {parryWeight} 招架条目，无法执行反制");
                return;
            }
            int effectId = parryEntry.HitEffectId;
            float stopDur = parryEntry.HitStopScale < 1f ? parryEntry.HitStopDuration : 0f;

            if(effectId <=0 )
            {
                GLog.Warning(LogTags.Combat, $"[TimelineParryWindowHandler] 实体 {_entity?.name} 的招架条目 {parryWeight} 未配置有效的 HitEffectId，无法执行反制");
                return;
            }
            // 3. 定义顿帧结束后的打断与反震受击动作回调
            Action onHitStopComplete = () =>
            {
                // 成功切招不取消已捕获反制；Player 关闭／重建则不执行旧连接的迟到回调。
                if (_disposed || _player == null || !ReferenceEquals(_player.Controller, controller) ||
                    controller.IsDisposed || _entity == null || !_entity.gameObject.activeInHierarchy ||
                    ctx.Attacker == null || ctx.Attacker.GetComponent<AS.ActionSystemPlayer>() != attackerPlayer ||
                    attackerPlayer != null && !ReferenceEquals(attackerPlayer.Controller, attackerController) ||
                    !CanHandleAttacker(ctx.Attacker, ctx.PrecomputedData)) return;
                // 等双方顿帧完全结束后，怪物的本次攻击才真正被打断并播放打断受击动作（如果之前裁决为被打断）
                var newReceiver = ctx.Attacker.HitReactionComponent as IActionHitReactionReceiver;
                var previousRequest = newReceiver?.LastRequest;
                ExecuteClash(ctx, effectId, 0f);

                // 兜底保障：若受击组件未生效，且裁决为打断，则下发受击动作打断
                var hitData = ctx.Attacker?.DataModule?.Get<HitReactionRuntimeData>();
                bool requestedByPipeline = newReceiver != null && !ReferenceEquals(previousRequest, newReceiver.LastRequest);
                if (!requestedByPipeline && (hitData == null || !hitData.InHitReaction))
                {
                    ApplyAttackerParriedReaction(ctx);
                }

                // 连续招架支持：契约注销延后至 OnParryWindowExit 统一执行，确保招架窗口期内后续连续攻击仍能正确识别契约
            };

            // 4. 攻守双方同时进入顿帧，并在顿帧结束时触发打断回调
            if (TimeManager.Instance != null && (ctx.Attacker?.Clock != null || _entity?.Clock != null))
            {
                TimeManager.Instance.RegisterHitStop(ctx.Attacker?.Clock, _entity?.Clock, stopDur, parryEntry.HitStopScale, onHitStopComplete);
            }
            else
            {
                // 无时钟环境（如纯逻辑单元测试）自愈保底：直接同步执行回调
                onHitStopComplete.Invoke();
            }
        }

        /// <summary>
        /// 招架成功反震攻击者打断动作下发（仅在受击组件未生效时兜底）
        /// </summary>
        private void ApplyAttackerParriedReaction(ParryClashContext clashCtx)
        {
            if (clashCtx == null || clashCtx.Attacker == null)
            {
                GLog.Warning(LogTags.Combat, "[TimelineParryWindowHandler] ApplyAttackerParriedReaction clashCtx 或 Attacker 为空");
                return;
            }
            if (!CanHandleAttacker(clashCtx.Attacker, clashCtx.PrecomputedData)) return;

            var preData = clashCtx.PrecomputedData;
            if (preData == null || !preData.IsValid)
            {
                var contract = CombatWarningManager.GetActiveContract(clashCtx.Attacker);
                if (contract != null)
                {
                    if (contract.PrecomputedData == null || !contract.PrecomputedData.IsValid)
                    {
                        ParryPreArbitrator.Precompute(contract);
                    }
                    preData = contract.PrecomputedData;
                }
            }

            if (preData != null && preData.IsValid && preData.WillInterrupt && (preData.TargetHitAction != null))
            {
                if (clashCtx.Attacker.GetComponent<AS.ActionSystemPlayer>() != null)
                {
                    // 普通管线与兜底共用同一新接收者；不得再向旧 Controller 下发动作。
                    var receiver = (IActionHitReactionReceiver)clashCtx.Attacker.HitReactionComponent;
                    receiver.RequestReaction(preData.TargetHitAction);
                    return;
                }

            }
        }

        /// <summary>
        /// 招架反制效果核心执行方法
        /// </summary>
        public void ExecuteClash(ParryClashContext ctx, int hitEffectId, float hitStopDuration)
        {
            if (_disposed || ctx == null || _entity == null || !CanHandleAttacker(ctx.Attacker, ctx.PrecomputedData)) return;
            ctx.IsConsumed = true;

            // 1. 获取反制配置 (由具体动作时间轴 ParryWindowClip 传入的 hitEffectId 驱动)
            var hitEffectCfg = ConfigManager.Instance?.GetHitEffect(hitEffectId);

            // 2. 与普通命中共用效果表来源；不读招架动作，也不按轻重招架补造打断力。
            int parryInterruptLevel = ActionResilienceHelper.GetInterruptLevel(hitEffectCfg);

            // 3. 构建标准受击管线上下文，由 HitPipeline 权威统筹执行全部数值属性、Buff、动作打断、转向与顿帧
            var pipeline = HitPipeline.Default;
            var pipeCtx = pipeline.AllocateContext();
            pipeCtx.Attacker = _entity;
            pipeCtx.Victim = ctx.Attacker;
            pipeCtx.HitEffectConfig = hitEffectCfg;
            pipeCtx.HitPoint = ctx.Attacker.transform.position;
            Vector3 hitDir = (ctx.Attacker.transform.position - _entity.transform.position).normalized;
            pipeCtx.HitDirection = hitDir;
            pipeCtx.ReactionAxis = -hitDir;
            pipeCtx.InterruptLevel = parryInterruptLevel;
            pipeCtx.EnableHitStop = hitStopDuration > 0f;
            pipeCtx.HitStopDuration = hitStopDuration;
            pipeCtx.HitStunDuration = hitStopDuration;
            var weight = ctx.Marker != null ? ctx.Marker.ParryWeight : ParryWeight.Heavy;
            pipeCtx.HitStopScale = (_entity as RoleEntity)?.Config?.AssistConfig?.GetParryEntry(weight)?.HitStopScale
                ?? ctx.PrecomputedData?.HitStopScale ?? 1f;
            pipeCtx.ResultFlags |= HitResultFlags.Parried;

            try { pipeline.Execute(pipeCtx); }
            finally { pipeline.ReleaseContext(pipeCtx); }
        }

        #endregion

        #region Helper Methods

        private bool TryGetParryAid(out AS.EventDefinition signal)
        {
            signal = null;
            if (_player == null || _player.Controller == null || _player.Controller.IsDisposed) return false;
            var input = _player.InputRuntime;
            if (input == null || input.IsDisposed) return false;
            if (!AS.InputAccessDependencies.TryValidate(typeof(TimelineParryWindowHandler), input, out string reason))
            {
                GLog.Warning(LogTags.Combat, reason);
                return false;
            }
            // 每次读取当前连接，切换输入集后不持有旧访问器；系统事件不受物理输入响应开关限制。
            return new InputAccess(input).TryGetParryAid(out signal);
        }

        private bool CanHandleAttacker(CharacterEntity attacker, ParryPrecomputedData precomputed = null)
        {
            if (attacker == null) return false;
            var player = attacker.GetComponent<AS.ActionSystemPlayer>();
            if (player == null) return false;
            string reason = "未安装已绑定的新受击接收者。";
            if (attacker.HitReactionComponent is IActionHitReactionReceiver receiver &&
                receiver.OwnerEntity == attacker && receiver.Bridge != null && receiver.Bridge.Player == player)
            {

                    var native = precomputed?.TargetHitAction;
                    if (native == null && attacker.Config?.hitReactionConfig != null)
                    {
                        var delta = _entity.transform.position - attacker.transform.position; delta.y = 0f;
                        float nativeAngle = delta.sqrMagnitude > 0.0001f ? Vector3.SignedAngle(attacker.transform.forward, delta, Vector3.up) : 0f;
                        attacker.Config.hitReactionConfig.TryResolveHitAction(HitReactionType.Parried, nativeAngle, 0f, out native);
                    }
                    if (receiver.Bridge.CanRequest(native, out reason)) return true;
                    GLog.Warning(LogTags.Combat, "[TimelineParryWindowHandler] 新攻击者原生反震出口未就绪：" + reason);
                    return false;
                
            }
            GLog.Warning(LogTags.Combat, "[TimelineParryWindowHandler] 新攻击者反震出口未就绪：" + reason);
            return false;
        }

        /// <summary>宿主先关闭 Player 再释放服务；只清自己的窗口、契约与 ClashHandler 登记。</summary>
        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _activeWindows.Clear();
            _currentClip = null;
            var parryData = _entity?.DataModule?.Get<ParryRuntimeData>();
            if (parryData != null && ReferenceEquals(parryData.ClashHandler, this))
            {
                parryData.Set(nameof(parryData.IsParrying), false);
                parryData.Set(nameof(parryData.ClashHandler), (IParryClashHandler)null);
                CleanContracts();
            }
            else _currentContract = null;
        }

        private void SetIsParrying(bool isParrying)
        {
            if (_entity?.DataModule != null)
            {
                var parryData = _entity.DataModule.Get<ParryRuntimeData>();
                if (parryData != null)
                {
                    parryData.Set(nameof(parryData.IsParrying), isParrying);
                    parryData.Set(nameof(parryData.ClashHandler), (IParryClashHandler)this);
                }
            }
        }

        private void EnsureClashContract()
        {
            AttackWarningMarker marker = null;
            var actionData = _entity?.DataModule?.Get<ActionRuntimeData>();
            if (actionData != null && actionData.MatchedWarningMarker != null)
            {
                marker = actionData.MatchedWarningMarker;
            }

            var existingContract = CombatWarningManager.GetActiveContractByRole(_entity);
            if (existingContract != null && existingContract.IsValid)
            {
                _currentContract = existingContract;
                return;
            }

            if (marker != null && marker.Attacker != null && marker.Attacker.gameObject.activeInHierarchy)
            {
                var attackerContract = CombatWarningManager.GetActiveContract(marker.Attacker);
                if (attackerContract != null)
                {
                    attackerContract.ParryRole = _entity;
                    attackerContract.Marker = marker;
                    _currentContract = attackerContract;
                    ParryPreArbitrator.Precompute(_currentContract);
                    return;
                }

                _currentContract = new ParryClashContract
                {
                    Attacker = marker.Attacker,
                    ParryRole = _entity,
                    Marker = marker,
                    IsResolved = false
                };
                CombatWarningManager.RegisterContract(_currentContract);
            }
        }

        private void CleanContracts()
        {
            if (_currentContract != null)
            {
                CombatWarningManager.UnregisterContract(_currentContract);
                _currentContract = null;
            }
            if (_entity != null)
            {
                CombatWarningManager.UnregisterContractsByRole(_entity);
            }
        }

        #endregion
    }
}
