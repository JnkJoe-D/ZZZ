// 复制来源：ATAdapters/Service/ATAttackWarningHandler.cs；仅适配技能要求查询与本播放清理。
using Game.Framework;
using ATEditor;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    public class TimelineAttackWarningHandler : IAttackWarningHandler, System.IDisposable
    {
        private readonly CharacterEntity _entity;
        private AttackWarningMarker _marker;
        public TimelineAttackWarningHandler(CharacterEntity entity)
        {
            _entity = entity;
            _marker = null;
        }
        public void RegisterWarningMarker(AttackWarningClip clip)
        {
            RegisterWarningMarker(clip, clip != null ? Time.time + clip.Duration : 0f);
        }

        public void RegisterWarningMarker(AttackWarningClip clip, float expectedHitTime)
        {
            if (clip == null) return;
            if (_marker != null)
            {
                CombatWarningManager.Unregister(_marker);
                _marker = null;
            }

            // 1. 初始信号继承自 Clip 配置
            WarningSignalType resolvedSignal = clip.SignalType;

            // 2. 核心动态裁决：若原本配置为黄光（可招架招式），检查当前玩家小队是否有足够支援点数
            if (resolvedSignal == WarningSignalType.Yellow_Parryable)
            {
                bool canParry = CheckPartyCanParry(clip.ParryWeight);
                if (!canParry)
                {
                    resolvedSignal = WarningSignalType.Red_Unparryable;
                    GLog.Info(LogTags.Combat, $"玩家小队支援点数不足以招架({clip.ParryWeight})，预警信号由 Yellow 转为 Red");
                }
            }

            AttackWarningMarker marker = new AttackWarningMarker
            {
                Attacker = _entity,
                SignalType = resolvedSignal,
                ParryWeight = clip.ParryWeight,
                DetectionRadius = clip.DetectionRadius > 0 ? clip.DetectionRadius : 10.0f,
                DetectionAngle = clip.DetectionAngle > 0 ? clip.DetectionAngle : 180.0f,
                CoverageShape = clip.CoverageShape,
                CoverageCenterOffset = clip.CoverageCenterOffset,
                ClashPositionOffset = clip.ClashPositionOffset,
                AllowInPlaceParry = clip.AllowInPlaceParry,
                RestrictedInnerRadius = clip.RestrictedInnerRadius,
                InPlaceLineTolerance = clip.InPlaceLineTolerance,
                StartTime = clip.StartTime,
                Duration = clip.Duration,
                DirectClashTimeOffset = clip.DirectClashTimeOffset,
                ExpectedHitTime = expectedHitTime > 0f ? expectedHitTime : Time.time + clip.Duration
            };
            if (CombatWarningManager.Register(marker))
            {
                _marker = marker;
            }
        }

        private static bool CheckPartyCanParry(ParryWeight weight)
        {
            var tm = TeamManager.Instance;
            if (tm == null || tm.LocalCharacter == null) return false;

            // 获取当前出场主控角色的下一个待切入队友
            PartyMember nextMember = tm.GetNextPartyMember(tm.LocalCharacter);
            if (nextMember?.Entity == null) return false;

            return CanPayParry(nextMember.Entity, weight);
        }

        internal static bool CanPayParry(RoleEntity incomingRole, ParryWeight weight)
        {
            if (incomingRole.Config is not RoleConfigAsset roleConfig || roleConfig.AssistConfig == null)
                return false;

            var assistCfg = roleConfig.AssistConfig;
            global::ActionSystem.ActionConfigAsset targetAction;
            if (assistCfg.SupportType == RoleAssistType.ParryAid)
            {
                targetAction = weight == ParryWeight.Light ? assistCfg.ParryLAction : assistCfg.ParryHAction;
            }
            else // EvasionAid
            {
                targetAction = assistCfg.EvasionAidAction;
            }

            int actionId = targetAction != null ? targetAction.ID : 0;
            if (actionId <= 0) return false;

            // 旧支援配置只提供明确的技能 ID，不把旧动作当作可播放的新动作，也不借用旧控制器。
            var skill = ConfigManager.Instance?.Tables?.TbSkill?.GetOrDefault(actionId);
            return SkillRequirements.Check(incomingRole.AttributeResolver, skill);
        }

        public void RegisterWarningMarker(WarningSignalType signalType, float detectionRadius, float detectionAngle)
        {
            if (_marker != null)
            {
                CombatWarningManager.Unregister(_marker);
                _marker = null;
            }

            AttackWarningMarker marker = new AttackWarningMarker
            {
                Attacker = _entity,
                SignalType = signalType,
                DetectionRadius = detectionRadius,
                DetectionAngle = detectionAngle
            };
            if (CombatWarningManager.Register(marker))
            {
                _marker = marker;
            }
        }

        public void UnregisterWarningMarker()
        {
            if(_marker != null)
            {
                CombatWarningManager.Unregister(_marker);
                _marker = null;
            }
        }

        /// <summary>只解除本次播放登记的标记；威胁会话仍由原管理器按挥刀生命周期维护。</summary>
        public void Dispose() => UnregisterWarningMarker();
    }
}
