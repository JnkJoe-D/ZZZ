using System;
using ATEditor;

namespace ActionSystem.Samples
{
    [Serializable, SubclassDisplayName("示例 / 继承前置动作"), SelectionCategory("动作状态")]
    public sealed class SamplePreviousActionCondition : IRouteCondition
    {
        public ActionConfigAsset RequiredAction;
        public bool Inverse;
        public bool Evaluate(in RouteEvaluationContext context)
        {
            if (RequiredAction == null || context.SourceSession?.PreviousAction == null) return Inverse;
            bool matched = context.SourceSession.PreviousAction == RequiredAction;
            return Inverse ? !matched : matched;
        }
    }
}
