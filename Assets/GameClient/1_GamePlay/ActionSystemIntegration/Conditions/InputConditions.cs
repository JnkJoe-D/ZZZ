using System;
using System.Collections.Generic;
using AS = global::ActionSystem;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;

namespace Game.GamePlay.ActionSystemIntegration.Conditions
{
    [Serializable, AS.SubclassDisplayName("输入按下状态"), AS.SelectionCategory("输入状态")]
    [MovedFrom(true, sourceNamespace: "ActionSystem", sourceAssembly: "Assembly-CSharp", sourceClassName: "InputHeldCondition")]
    public sealed class InputHeldCondition : AS.IInputCondition
    {
        [SerializeField, AS.InputDefinitionReference] private AS.InputDefinition _input;
        [SerializeField] private bool _expectedHeld = true;

        public AS.InputDefinition Input => _input;
        public bool ExpectedHeld => _expectedHeld;
        public bool Evaluate(in AS.InputConditionContext context) =>
            _input != null && context.Inputs.TryGet(_input, out var state) && state.IsPressed == _expectedHeld;
    }

    // 从旧 Vector2MoveInputCondition 提炼：输入语义由配置指定，不绑定角色移动组件。
    [Serializable, AS.SubclassDisplayName("输入向量区间"), AS.SelectionCategory("输入向量")]
    [MovedFrom(true, sourceNamespace: "ActionSystem", sourceAssembly: "Assembly-CSharp", sourceClassName: "InputVector2RangeCondition")]
    public sealed class InputVector2RangeCondition : AS.IInputCondition
    {
        [AS.InputDefinitionReference(AS.InputValueKind.Vector2)]
        public AS.InputDefinition Input;
        public Vector2 Min = -Vector2.one;
        public Vector2 Max = Vector2.one;

        public bool Evaluate(in AS.InputConditionContext context)
        {
            if (Input == null || Input.ValueKind != AS.InputValueKind.Vector2 ||
                !context.Inputs.TryGet(Input, out var sample)) return false;
            return sample.Value.x >= Min.x && sample.Value.x <= Max.x &&
                sample.Value.y >= Min.y && sample.Value.y <= Max.y;
        }
    }

    // 沿用旧 KeyInputConditionGroup 的 AND/OR 嵌套；可对整组取反。
    [Serializable, AS.SubclassDisplayName("输入条件组"), AS.SelectionCategory("组合条件")]
    [MovedFrom(true, sourceNamespace: "ActionSystem", sourceAssembly: "Assembly-CSharp", sourceClassName: "InputConditionGroup")]
    public sealed class InputConditionGroup : AS.IInputCondition
    {
        public AS.ConditionCombineMode Combine;
        public bool Inverse;
        [SerializeReference, AS.RouteImplementation(typeof(AS.IInputCondition))]
        public List<AS.IInputCondition> Conditions = new();

        public bool Evaluate(in AS.InputConditionContext context)
        {
            if (Conditions == null || Conditions.Count == 0) return false;
            bool result = Combine == AS.ConditionCombineMode.AllMatch_AND;
            foreach (var condition in Conditions)
            {
                bool pass = condition != null && condition.Evaluate(context);
                if (Combine == AS.ConditionCombineMode.AllMatch_AND && !pass) { result = false; break; }
                if (Combine == AS.ConditionCombineMode.AnyMatch_OR && pass) { result = true; break; }
            }
            return Inverse ? !result : result;
        }
    }
}
