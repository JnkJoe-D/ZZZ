using System;
using System.Collections.Generic;
using ATEditor;
using UnityEngine;
using UnityEngine.Serialization;

namespace ActionSystem
{
    public enum RouteArbitrationTiming
    {
        [InspectorName("帧末延迟裁决")] Deferred = 0,
        [InspectorName("即时抢占裁决")] Immediate = 10
    }
    public enum RouteSingleModifierCheckTiming { EveryFrameInWindow = 0, OnWindowEnter = 10, OnWindowExit = 20 }
    public enum ConditionCombineMode { AllMatch_AND = 0, AnyMatch_OR = 10 }

    public sealed class RouteImplementationAttribute : PropertyAttribute
    {
        public Type BaseType { get; }
        public RouteImplementationAttribute(Type baseType) { BaseType = baseType; }
    }
    public sealed class RouteWindowReferenceAttribute : PropertyAttribute
    {
        public Type[] AllowedTypes { get; }
        public RouteWindowReferenceAttribute(params Type[] allowedTypes) { AllowedTypes = allowedTypes; }
    }
    [AttributeUsage(AttributeTargets.Class)]
    public sealed class SubclassDisplayNameAttribute : Attribute
    {
        public string DisplayName { get; }
        public SubclassDisplayNameAttribute(string displayName) { DisplayName = displayName; }
    }
    public interface IRouteCondition { bool Evaluate(in RouteEvaluationContext context); }

    [Serializable]
    public sealed class RouteModifierCheck
    {
        [SerializeReference, RouteImplementation(typeof(IInputCondition))]
        public IInputCondition InputCondition;
        public bool Inverse;
        public bool Evaluate(in RouteEvaluationContext context)
        {
            var inputContext = new InputConditionContext(context.Inputs, context.Input);
            var value = InputCondition != null && InputCondition.Evaluate(inputContext);
            return Inverse ? !value : value;
        }
    }

    /// <summary>从业务 ActionRoute 提炼；保留目标、仲裁、触发策略、额外条件的原有组织。</summary>
    [Serializable]
    public sealed class ActionRoute
    {
        [Header("执行目标"), SerializeReference, FormerlySerializedAs("_targets")]
        public List<RouteExecutionTarget> Targets = new() { new ActionRouteTarget() };
        [Header("仲裁执行"), FormerlySerializedAs("_priority")]
        public int Priority;
        [FormerlySerializedAs("_arbitrationTiming")]
        public RouteArbitrationTiming ArbitrationTiming;
        [Header("触发策略"), SerializeReference, RouteImplementation(typeof(IRouteTrigger)), FormerlySerializedAs("_trigger")]
        public IRouteTrigger TriggerStrategy;
        [Header("额外条件"), FormerlySerializedAs("_conditionCombine")]
        public ConditionCombineMode ExtraConditionCombine;
        [SerializeReference, RouteImplementation(typeof(IRouteCondition)), FormerlySerializedAs("_conditions")]
        public List<IRouteCondition> ExtraConditions = new();
        [Header("提交操作"), SerializeReference, RouteImplementation(typeof(IRouteCommitOperation))]
        [Tooltip("所有操作都需通过只读检查；仅胜出路由按此列表顺序提交，不再重复配置同内容费用条件。")]
        public List<IRouteCommitOperation> CommitOperations = new();
        public IRouteTrigger Trigger => TriggerStrategy;
        public IReadOnlyList<IRouteCondition> Conditions => ExtraConditions;
        public ConditionCombineMode ConditionCombine => ExtraConditionCombine;
        public ActionRouteTarget GetActionTarget() => Targets?.Find(t => t is ActionRouteTarget) as ActionRouteTarget;
        public bool IsValid()
        {
            if (Targets == null) return false;
            int actions = 0, valid = 0;
            foreach (var target in Targets)
            {
                if (target is ActionRouteTarget) actions++;
                if (target != null && target.IsValid()) valid++;
            }
            return valid > 0 && actions <= 1;
        }
    }

    public static class CommandRouteEvaluator
    {
        public static bool MatchesInputModifiers(IReadOnlyList<RouteModifierCheck> conditions,
            in RouteEvaluationContext context, ConditionCombineMode combine)
        {
            if (conditions == null || conditions.Count == 0) return true;
            foreach (var condition in conditions)
            {
                bool pass = condition != null && condition.Evaluate(context);
                if (combine == ConditionCombineMode.AllMatch_AND && !pass) return false;
                if (combine == ConditionCombineMode.AnyMatch_OR && pass) return true;
            }
            return combine == ConditionCombineMode.AllMatch_AND;
        }
    }
}
