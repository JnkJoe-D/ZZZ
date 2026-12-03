// 复制改编旧 KeyInputCondition.cs 和 TransitionConditions.cs 的移动条件。
// 派生向量需要实例服务，归额外条件，不改变输入触发源与物理按键条件。
using System;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Conditions
{
    [Serializable]
    public abstract class MovementConditionBase : AS.IRouteCondition
    {
        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var movement = context.Services?.GetService(typeof(MovementInput)) as MovementInput;
            return movement != null && movement.IsEnabled && Check(movement);
        }

        protected abstract bool Check(MovementInput movement);
    }

    [Serializable, AS.SubclassDisplayName("是否有原始移动输入"), AS.SelectionCategory("移动输入")]
    public sealed class MoveInputCondition : MovementConditionBase
    {
        protected override bool Check(MovementInput movement) => movement.HasRawMoveInput;
    }

    // 旧 MoveInputCondition2 与 HasMovementInputCondition 使用相同判断，统一为本类。
    [Serializable, AS.SubclassDisplayName("是否有移动输入(阻尼)"), AS.SelectionCategory("移动输入")]
    public sealed class HasMovementInputCondition : MovementConditionBase
    {
        public bool Expected = true;
        protected override bool Check(MovementInput movement) => movement.HasMoveInput == Expected;
    }

    [Serializable, AS.SubclassDisplayName("是否已失去移动输入"), AS.SelectionCategory("移动输入")]
    public sealed class LostMoveInputCondition : MovementConditionBase
    {
        protected override bool Check(MovementInput movement) => !movement.HasMoveInput;
    }

    [Serializable, AS.SubclassDisplayName("移动输入向量条件"), AS.SelectionCategory("移动输入")]
    public sealed class Vector2MoveInputCondition : MovementConditionBase
    {
        [Range(-1, 1)] public float XMin;
        [Range(-1, 1)] public float XMax;
        [Range(-1, 1)] public float YMin;
        [Range(-1, 1)] public float YMax;

        protected override bool Check(MovementInput movement)
        {
            Vector2 direction = movement.Smoothed;
            return direction.x >= XMin && direction.x <= XMax &&
                direction.y >= YMin && direction.y <= YMax;
        }
    }

    [Serializable, AS.SubclassDisplayName("180度转向输入条件"), AS.SelectionCategory("移动输入")]
    public sealed class MoveTurnAroundCondition : MovementConditionBase
    {
        [Tooltip("原始向量与残留向量的最小夹角（度）。"), Range(60f, 180f)]
        public float MinAngle = 135f;
        [Tooltip("要求原始移动向量有效；不用于推导物理 IsPressed。")]
        public bool RequireRawInput = true;
        public bool RequireResidualInput = true;

        protected override bool Check(MovementInput movement)
        {
            if (RequireRawInput && !movement.HasRawMoveInput) return false;
            if (RequireResidualInput && !movement.HasResidualMoveInput) return false;
            Vector2 raw = movement.Raw;
            Vector2 residual = movement.Residual;
            if (raw.sqrMagnitude < 0.001f || residual.sqrMagnitude < 0.001f) return false;
            return Vector2.Angle(residual, raw) >= MinAngle;
        }
    }

    [Serializable, AS.SubclassDisplayName("移动输入变化量条件"), AS.SelectionCategory("移动输入")]
    public sealed class MoveInputDeltaCondition : MovementConditionBase
    {
        [Tooltip("原始向量减残留向量的最小长度。"), Range(0.1f, 2f)]
        public float MinDeltaMagnitude = 1.2f;
        protected override bool Check(MovementInput movement) =>
            (movement.Raw - movement.Residual).magnitude >= MinDeltaMagnitude;
    }

    [Serializable, AS.SubclassDisplayName("是否是原始移动短输入"), AS.SelectionCategory("移动输入")]
    public sealed class ShortMoveInputCondition : AS.IRouteCondition
    {
        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            var services = context.Services?.GetService(typeof(ActionServices)) as ActionServices;
            if (services?.Actor is not RoleEntity role || services.Movement?.IsEnabled != true) return false;
            // 沿用旧规则：指动作起手后短时间内，不是按键 Held 的按住时长。
            if (context.SourceSession?.StartedAt is double startedAt && role.Config?.InputConfig != null)
                return Time.timeAsDouble - startedAt <= role.Config.InputConfig.MoveShortInputThreshold;
            var runtime = services.RuntimeData[typeof(ActionRuntimeData)] as ActionRuntimeData;
            return runtime != null && runtime.IsShortMoveInput;
        }
    }
}
