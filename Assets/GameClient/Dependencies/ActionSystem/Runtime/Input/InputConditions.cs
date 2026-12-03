using UnityEngine;

namespace ActionSystem
{
    /// <summary>输入条件仅消费输入采样和状态，不访问动作会话或业务服务。</summary>
    public readonly struct InputConditionContext
    {
        public InputState Inputs { get; }
        public InputSignal Signal { get; }

        public InputConditionContext(InputState inputs, InputSignal signal)
        {
            Inputs = inputs;
            Signal = signal;
        }
    }

    public interface IInputCondition
    {
        bool Evaluate(in InputConditionContext context);
    }

    /// <summary>扩展字段可复用绑定集输入选择器；只描述字段需求，不提供任何具体条件。</summary>
    [System.AttributeUsage(System.AttributeTargets.Field)]
    public sealed class InputDefinitionReferenceAttribute : PropertyAttribute
    {
        public InputValueKind? ValueKind { get; }
        public InputDefinitionReferenceAttribute() { }
        public InputDefinitionReferenceAttribute(InputValueKind valueKind) { ValueKind = valueKind; }
    }
}
