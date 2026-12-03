using System;
using UnityEngine;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Conditions
{
    /// <summary>让输入判断参与完整路由条件的 OR／嵌套组合，不把业务条件塞回输入接口。</summary>
    [Serializable, AS.SubclassDisplayName("输入条件判断"), AS.SelectionCategory("组合条件")]
    public sealed class InputConditionRequirement : AS.IRouteCondition
    {
        [SerializeReference, AS.RouteImplementation(typeof(AS.IInputCondition))]
        public AS.IInputCondition Condition;
        public bool Inverse;

        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            if (Condition == null) return false;
            bool result = Condition.Evaluate(new AS.InputConditionContext(context.Inputs, context.Input));
            return Inverse ? !result : result;
        }
    }
}
