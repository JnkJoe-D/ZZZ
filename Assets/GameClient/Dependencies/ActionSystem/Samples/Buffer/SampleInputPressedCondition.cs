using System;
using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    [Serializable, SubclassDisplayName("示例 / Buffer 输入按下"), SelectionCategory("输入状态")]
    public sealed class SampleInputPressedCondition : IInputCondition
    {
        [SerializeField, InputDefinitionReference] private InputDefinition _input;
        [SerializeField] private bool _expectedHeld = true;
        public bool Evaluate(in InputConditionContext context) =>
            _input != null && context.Inputs.IsPressed(_input) == _expectedHeld;
    }

}
