using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Scripting.APIUpdating;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Conditions
{
    // 提炼来源：旧 TransitionConditions.cs 的 PreviousActionCondition；历史索引改为实例前置资产。
    [Serializable, AS.SubclassDisplayName("前置动作条件"), AS.SelectionCategory("动作状态")]
    [MovedFrom(true, sourceNamespace: "ActionSystem", sourceAssembly: "Assembly-CSharp", sourceClassName: "PreviousActionCondition")]
    public sealed class PreviousActionCondition : AS.IRouteCondition
    {
        public AS.ActionConfigAsset RequiredAction;
        public bool Inverse;
        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            if (RequiredAction == null || context.SourceSession?.PreviousAction == null) return Inverse;
            bool matched = context.SourceSession.PreviousAction == RequiredAction;
            return Inverse ? !matched : matched;
        }
    }

    /// <summary>额外条件使用完整路由上下文；项目条件可通过 Services 查询角色/怪物能力。</summary>
    [Serializable, AS.SubclassDisplayName("来源动作"), AS.SelectionCategory("动作状态")]
    [MovedFrom(true, sourceNamespace: "ActionSystem", sourceAssembly: "Assembly-CSharp", sourceClassName: "SourceActionCondition")]
    public sealed class SourceActionCondition : AS.IRouteCondition
    {
        public AS.ActionConfigAsset RequiredAction;
        public bool Inverse;

        public bool Evaluate(in AS.RouteEvaluationContext context)
        {
            if (RequiredAction == null || context.SourceSession == null) return false;
            bool matches = context.SourceSession.Action == RequiredAction;
            return Inverse ? !matches : matches;
        }
    }

    [Serializable, AS.SubclassDisplayName("请求来源"), AS.SelectionCategory("请求状态")]
    [MovedFrom(true, sourceNamespace: "ActionSystem", sourceAssembly: "Assembly-CSharp", sourceClassName: "RequestKindCondition")]
    public sealed class RequestKindCondition : AS.IRouteCondition
    {
        public AS.RouteRequestKind Kind;
        public bool Evaluate(in AS.RouteEvaluationContext context) => context.Kind == Kind;
    }

    [Serializable, AS.SubclassDisplayName("额外条件组"), AS.SelectionCategory("组合条件")]
    [MovedFrom(true, sourceNamespace: "ActionSystem", sourceAssembly: "Assembly-CSharp", sourceClassName: "RouteConditionGroup")]
    public sealed class RouteConditionGroup : AS.IRouteCondition
    {
        public AS.ConditionCombineMode Combine;
        public bool Inverse;
        [SerializeReference, AS.RouteImplementation(typeof(AS.IRouteCondition))]
        public List<AS.IRouteCondition> Conditions = new();

        public bool Evaluate(in AS.RouteEvaluationContext context)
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
