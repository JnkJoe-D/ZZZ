// 复制改编自 Action/Route/Condition/ExtraCondition/TransitionConditions.cs。
// 条件仅读取注入的实例数据，不调用旧 ActionController，也不在判断中写运行状态。
using System;
using ATEditor;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Conditions
{
    [Serializable, AS.SubclassDisplayName("极限闪避后反击窗口"), AS.SelectionCategory("角色状态")]
    public sealed class PerfectEvadeCounterCondition : AS.IRouteCondition
    {
        [Tooltip("成功规避后的有效秒数")] public float Seconds = .5f;
        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            return services?.RuntimeData?[typeof(EvadeRuntimeData)] is EvadeRuntimeData evade &&
                   evade.CanCounter(Seconds, context.Input.Timestamp);
        }
    }

    [Serializable, AS.SubclassDisplayName("是否处于极限视界"), AS.SelectionCategory("角色状态")]
    [MovedFrom(true, sourceNamespace: "Game.GamePlay.ActionSystemIntegration", sourceAssembly: "Assembly-CSharp", sourceClassName: "ZZZBulletTimeCondition")]
    public sealed class BulletTimeCondition : AS.IRouteCondition
    {
        [Tooltip("反转结果：不在极限视界窗口中时满足。")]
        public bool Inverse;

        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            if (services?.RuntimeData == null) return false;
            // EntityDataModule.Get 会自动创建状态；只读条件使用索引器查询已存在数据。
            var evade = services.RuntimeData[typeof(EvadeRuntimeData)] as EvadeRuntimeData;
            bool active = evade != null && evade.IsInBulletTimeWindow;
            return Inverse ? !active : active;
        }
    }

    [Serializable, AS.SubclassDisplayName("是否有锁定目标"), AS.SelectionCategory("目标状态")]
    [MovedFrom(true, sourceNamespace: "Game.GamePlay.ActionSystemIntegration", sourceAssembly: "Assembly-CSharp", sourceClassName: "ZZZHasTargetCondition")]
    public sealed class HasTargetCondition : AS.IRouteCondition
    {
        public bool Inverse;
        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            if (services == null) return false;
            bool hasTarget = services.Actor?.TargetFinder?.GetTarget() != null;
            return Inverse ? !hasTarget : hasTarget;
        }
    }

    [Serializable, AS.SubclassDisplayName("招架强度"), AS.SelectionCategory("角色状态")]
    [MovedFrom(true, sourceNamespace: "Game.GamePlay.ActionSystemIntegration", sourceAssembly: "Assembly-CSharp", sourceClassName: "ZZZParryWeightCondition")]
    public sealed class ParryWeightCondition : AS.IRouteCondition
    {
        public ParryWeight ExpectedWeight = ParryWeight.Heavy;
        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            var parry = services?.RuntimeData?[typeof(ParryRuntimeData)] as ParryRuntimeData;
            return parry != null && parry.LastParryWeight == ExpectedWeight;
        }
    }

    [Serializable, AS.SubclassDisplayName("目标距离条件"), AS.SelectionCategory("目标状态")]
    public sealed class TargetDistanceCondition : AS.IRouteCondition
    {
        public DistanceComparisonMode Mode = DistanceComparisonMode.LessThan;
        [Tooltip("距离阈值／区间下限（米）。")]
        public float DistanceThreshold = 2.5f;
        [AS.RouteShowIf(nameof(Mode), DistanceComparisonMode.Between, DistanceComparisonMode.Outside)]
        public float MaxDistance = 6f;
        [Tooltip("无目标时直接匹配；未勾选时按无穷远处理。")]
        public bool TreatNoTargetAsMatch;

        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            var actor = services?.Actor;
            if (actor == null) return false;
            Transform target = actor.TargetFinder?.GetTarget();
            if (target == null)
                return TreatNoTargetAsMatch || Mode == DistanceComparisonMode.GreaterThanOrEqual ||
                    Mode == DistanceComparisonMode.Outside;
            float distance = Vector3.Distance(actor.transform.position, target.position);
            return Mode switch
            {
                DistanceComparisonMode.LessThan => distance < DistanceThreshold,
                DistanceComparisonMode.GreaterThanOrEqual => distance >= DistanceThreshold,
                DistanceComparisonMode.Between => distance >= DistanceThreshold && distance <= MaxDistance,
                DistanceComparisonMode.Outside => distance < DistanceThreshold || distance > MaxDistance,
                _ => false
            };
        }
    }

    [Serializable, AS.SubclassDisplayName("正在等待切出"), AS.SelectionCategory("角色状态")]
    public sealed class SwitchOutPendingCondition : AS.IRouteCondition
    {
        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            if (services?.Actor is not RoleEntity) return false;
            var state = services.RuntimeData[typeof(SwitchRuntimeData)] as SwitchRuntimeData;
            // 连携合轴仍需要 Auto2 等攻击续段，只有普通切出动作的自动窗口失效。
            return state != null && state.IsSwitchOutPending &&
                !(state.HideOnSwitchExecute && context.ActiveWindow?.Tag == "SwitchAuto");
        }
    }

    [Serializable, AS.SubclassDisplayName("战斗预警判定（只读）"), AS.SelectionCategory("战斗预警")]
    public sealed class CombatWarningCondition : AS.IRouteCondition
    {
        public WarningSignalType WarningType = WarningSignalType.Yellow_Parryable;
        [Tooltip("要求角色位于实际攻击覆盖域；未配置形状时沿用半探测距离兜底。")]
        public bool RequireInCoverageArea;

        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            return services?.Actor is RoleEntity role && FindMatch(role) != null;
        }

        // BE04 的预警提交操作复用同一匹配规则；条件本身不写 MatchedWarningMarker。
        internal AttackWarningMarker FindMatch(RoleEntity role)
        {
            var marker = CombatWarningManager.GetValidWarning(role, WarningType);
            if (marker == null || !RequireInCoverageArea) return marker;
            if (marker.CoverageShape != null)
                return marker.IsPositionInCoverage(role.transform.position) ? marker : null;
            if (marker.Attacker == null) return null;
            float distance = (marker.DetectionRadius > 0
                ? marker.DetectionRadius : CombatWarningManager.DefaultDetectionRadius) * 0.5f;
            Vector3 toActor = role.transform.position - marker.Attacker.transform.position;
            toActor.y = 0f;
            return toActor.sqrMagnitude <= distance * distance ? marker : null;
        }
    }

    [Serializable, AS.SubclassDisplayName("是否处于失衡"), AS.SelectionCategory("怪物状态")]
    public sealed class IsStunCondition : AS.IRouteCondition
    {
        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            return services?.Actor is MonsterEntity monster && monster.StateMachine?.CurrentState is MonsterStunState;
        }
    }
}
