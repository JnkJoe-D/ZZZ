// 提炼来源：Assets/GameClient/1_GamePlay/Action/Route/Trigger/IRouteTrigger.cs。保留原交互/配置语义，项目依赖通过通用契约替换。
using System;
using System.Collections.Generic;
using ATEditor;
using UnityEngine.Serialization;
using UnityEngine;

namespace ActionSystem
{
    public interface IRouteTrigger
    {
        RouteWindow RequiredWindow { get; }
        bool Evaluate(in RouteEvaluationContext context);
    }

    [Serializable]

    [SubclassDisplayName("输入指令触发")]
    public class IntentCommandTrigger : IRouteTrigger
    {
        [FormerlySerializedAs("_input")]
        public InputDefinition RequiredInput;
        [FormerlySerializedAs("_phase")]
        public InputPhase RequiredPhase;

        [SerializeReference, FormerlySerializedAs("_requiredWindow")]
        [RouteWindowReference(typeof(BufferRouteWindow), typeof(ExecuteRouteWindow))]
        public RouteWindow RequiredWindow;
        RouteWindow IRouteTrigger.RequiredWindow => RequiredWindow;

        [Tooltip("多输入修饰条件之间的逻辑关系：AND (全部满足) 或 OR (任一满足)")]
        public ConditionCombineMode ConditionCombine = ConditionCombineMode.AllMatch_AND;

        public List<RouteModifierCheck> InputConditions = new List<RouteModifierCheck>();

        public bool Evaluate(in RouteEvaluationContext context)
        {
            if (context.Kind != RouteRequestKind.Input) return false;
            var inputPayload = context.Input;

            if (inputPayload.Definition != RequiredInput) return false;
            if (inputPayload.Phase != RequiredPhase) return false;
            // Held 是长按事件；延迟裁决时必须仍按住，不能凭旧快照在松手后执行。
            if (RequiredPhase == InputPhase.Held &&
                (!inputPayload.IsPressed || !context.Inputs.IsPressed(RequiredInput))) return false;

            if (!context.MatchesWindow(RequiredWindow)) return false;

            return CommandRouteEvaluator.MatchesInputModifiers(InputConditions, context, ConditionCombine);
        }
    }

    [Serializable]
    [SubclassDisplayName("直接动作请求")]
    public class DirectAssetTrigger : IRouteTrigger
    {
        [SerializeReference, FormerlySerializedAs("_requiredWindow")]
        [RouteWindowReference(typeof(BufferRouteWindow), typeof(ExecuteRouteWindow))]
        public RouteWindow RequiredWindow;
        RouteWindow IRouteTrigger.RequiredWindow => RequiredWindow;
        public bool Evaluate(in RouteEvaluationContext context)
        {
            if (context.Kind != RouteRequestKind.DirectAsset) return false;
            
            // 如果指定了窗口，必须满足匹配；若处于全局/空闲状态（activeWindow == null）且未指定窗口（RequiredWindow == null），允许直接切入
            if (!context.MatchesWindow(RequiredWindow)) return false;

            return true;
        }
    }

    [Serializable]
    [SubclassDisplayName("系统事件触发")]
    public class SystemEventTrigger : IRouteTrigger
    {
        public EventDefinition EventType;

        [SerializeReference, FormerlySerializedAs("_requiredWindow")]
        [RouteWindowReference(typeof(BufferRouteWindow), typeof(ExecuteRouteWindow))]
        public RouteWindow RequiredWindow;
        RouteWindow IRouteTrigger.RequiredWindow => RequiredWindow;

        [Tooltip("多输入修饰条件之间的逻辑关系：AND (全部满足) 或 OR (任一满足)")]
        public ConditionCombineMode ConditionCombine = ConditionCombineMode.AllMatch_AND;

        public List<RouteModifierCheck> InputConditions = new List<RouteModifierCheck>();

        public bool Evaluate(in RouteEvaluationContext context)
        {
            if (context.Kind != RouteRequestKind.SystemEvent) return false;
            
            if (context.Event != EventType) return false;

            if (!context.MatchesWindow(RequiredWindow)) return false;

            return CommandRouteEvaluator.MatchesInputModifiers(InputConditions, context, ConditionCombine);
        }
    }

    [Serializable]
    [SubclassDisplayName("自动过渡触发")]
    public class AutoTransitionTrigger : IRouteTrigger
    {
        public RouteSingleModifierCheckTiming Timing = RouteSingleModifierCheckTiming.OnWindowExit;

        [SerializeReference, FormerlySerializedAs("_requiredWindow")]
        [RouteWindowReference(typeof(AutoRouteWindow))]
        public RouteWindow RequiredWindow;
        RouteWindow IRouteTrigger.RequiredWindow => RequiredWindow;

        [Tooltip("多输入修饰条件之间的逻辑关系：AND (全部满足) 或 OR (任一满足)")]
        public ConditionCombineMode ConditionCombine = ConditionCombineMode.AllMatch_AND;

        public List<RouteModifierCheck> InputConditions = new List<RouteModifierCheck>();

        public bool Evaluate(in RouteEvaluationContext context)
        {
            // 自动过渡只评估自动请求。
            if (context.Kind != RouteRequestKind.Automatic) return false;

            if (!context.MatchesWindow(RequiredWindow)) return false;
            
            if (Timing != context.Timing)
                return false;

            return CommandRouteEvaluator.MatchesInputModifiers(InputConditions, context, ConditionCombine);
        }
    }

    [Serializable]

    [SubclassDisplayName("纯条件触发")]
    public class ConditionOnlyTrigger : IRouteTrigger
    {
        public RouteSingleModifierCheckTiming Timing = RouteSingleModifierCheckTiming.EveryFrameInWindow;

        [SerializeReference, FormerlySerializedAs("_requiredWindow")]
        [RouteWindowReference(typeof(AutoRouteWindow))]
        public RouteWindow RequiredWindow;
        RouteWindow IRouteTrigger.RequiredWindow => RequiredWindow;

        [Tooltip("多输入修饰条件之间的逻辑关系：AND (全部满足) 或 OR (任一满足)")]
        public ConditionCombineMode ConditionCombine = ConditionCombineMode.AllMatch_AND;

        public List<RouteModifierCheck> InputConditions = new List<RouteModifierCheck>();

        public bool Evaluate(in RouteEvaluationContext context)
        {
            // 纯条件策略只评估自动请求。
            if (context.Kind != RouteRequestKind.Automatic) return false;

            if (!context.MatchesWindow(RequiredWindow)) return false;
            
            if (Timing != context.Timing)
                return false;

            // 如果没有任何条件，直接返回 false
            if (InputConditions == null || InputConditions.Count == 0) return false;

            return CommandRouteEvaluator.MatchesInputModifiers(InputConditions, context, ConditionCombine);
        }
    }
}
