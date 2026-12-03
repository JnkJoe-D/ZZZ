using System;
using System.Collections.Generic;
using ATEditor;

namespace ActionSystem
{
    /// <summary>提交时的路由快照；不携带可变指令或共享实例状态。</summary>
    public sealed class RouteCandidate
    {
        public ActionConfigAsset TargetAction { get; }
        public RouteWindow RequiredWindow { get; }
        public IReadOnlyList<RouteExecutionTarget> Targets { get; }
        public IReadOnlyList<IRouteCommitOperation> CommitOperations { get; }
        internal ActionRoute SourceRoute { get; }
        private readonly IRouteTrigger _trigger;
        private readonly IReadOnlyList<IRouteCondition> _conditions;
        private readonly ConditionCombineMode _conditionCombine;
        private readonly bool _validTargets;
        public int Priority { get; }
        public int RouteOrder { get; }
        public RouteArbitrationTiming ArbitrationTiming { get; }
        public TimelineTimeParameters Time { get; }
        public TimelineTransitionParameters Transition { get; }

        internal RouteCandidate(ActionSession source, ActionRoute route, int routeOrder)
        {
            _trigger = route.Trigger;
            RequiredWindow = route.Trigger.RequiredWindow?.Clone();
            SourceRoute = route;
            var targets = new List<RouteExecutionTarget>();
            foreach (var target in route.Targets)
                if (target != null && target.IsValid()) targets.Add(target);
            Targets = targets.AsReadOnly();
            CommitOperations = route.CommitOperations != null
                ? new List<IRouteCommitOperation>(route.CommitOperations).AsReadOnly()
                : Array.Empty<IRouteCommitOperation>();
            _conditions = new List<IRouteCondition>(route.Conditions).AsReadOnly();
            _conditionCombine = route.ConditionCombine;
            var actionCount = 0;
            _validTargets = Targets.Count > 0;
            foreach (var target in Targets)
            {
                if (target == null) _validTargets = false;
                if (target is ActionRouteTarget action)
                {
                    actionCount++;
                    TargetAction = action.Action;
                }
            }
            _validTargets &= actionCount <= 1;
            Priority = route.Priority;
            RouteOrder = routeOrder;
            ArbitrationTiming = route.ArbitrationTiming;
            source.Action.TransitionTable.Resolve(GetExecutableAction(source), out var time, out var transition);
            Time = time;
            Transition = transition;
        }

        internal bool CanExecute(in RouteEvaluationContext context)
        {
            if (!_validTargets || context.SourceSession.IsRouteConsumed(SourceRoute) || !_trigger.Evaluate(context)) return false;
            if (context.Kind == RouteRequestKind.DirectAsset && TargetAction != null &&
                TargetAction != context.RequestedAction) return false;
            var conditionsPass = _conditions.Count == 0 || _conditionCombine == ConditionCombineMode.AllMatch_AND;
            foreach (var condition in _conditions)
            {
                var passes = condition != null && condition.Evaluate(context);
                if (_conditionCombine == ConditionCombineMode.AllMatch_AND && !passes) return false;
                if (_conditionCombine == ConditionCombineMode.AnyMatch_OR && passes) { conditionsPass = true; break; }
            }
            if (!conditionsPass) return false;
            bool hasTarget = false;
            foreach (var target in Targets)
            {
                if (!context.SourceSession.CanExecuteTarget(SourceRoute, target)) continue;
                if (!target.CanExecute(context)) return false;
                hasTarget = true;
            }
            return hasTarget && CanCommit(context);
        }

        internal List<RouteExecutionTarget> CollectExecutableTargets(ActionSession source)
        {
            var targets = new List<RouteExecutionTarget>();
            foreach (var target in Targets)
                if (source.CanExecuteTarget(SourceRoute, target)) targets.Add(target);
            return targets;
        }

        internal ActionConfigAsset GetExecutableAction(ActionSession source)
        {
            foreach (var target in Targets)
                if (target is ActionRouteTarget action && source.CanExecuteTarget(SourceRoute, target)) return action.Action;
            return null;
        }

        internal bool CanCommit(in RouteEvaluationContext context)
        {
            var targetAction = GetExecutableAction(context.SourceSession);
            foreach (var operation in CommitOperations)
                if (operation == null || !operation.CanCommit(context, targetAction)) return false;
            return true;
        }
    }

    internal static class RouteResolver
    {
        public static IReadOnlyList<RouteCandidate> Collect(in RouteEvaluationContext context,
            RouteWindowRouter windows)
        {
            var candidates = new List<RouteCandidate>();
            var routes = new List<WindowRouteEntry>();
            context.SourceSession.RouteTable.CollectRoutes(context.ActiveWindow, windows, routes);
            for (var i = 0; i < routes.Count; i++)
            {
                var route = routes[i].Route;
                if (route?.Trigger == null || !route.IsValid() || !IsWindowAllowed(context, route.Trigger.RequiredWindow, windows) ||
                    !route.Trigger.Evaluate(context)) continue;
                try
                {
                    var candidate = new RouteCandidate(context.SourceSession, route, routes[i].Order);
                    if (candidate.CanExecute(context)) candidates.Add(candidate);
                }
                catch (ArgumentOutOfRangeException)
                {
                    // 一个目标参数无效，不应挡住其他正常候选；没有任何正常候选时拒绝提交。
                }
            }
            return candidates.AsReadOnly();
        }

        internal static bool IsWindowAllowed(in RouteEvaluationContext context, RouteWindow required,
            RouteWindowRouter windows)
        {
            if (context.Kind == RouteRequestKind.Automatic)
                return context.ActiveWindow != null && context.MatchesWindow(required) &&
                    (context.Timing == RouteSingleModifierCheckTiming.OnWindowExit || windows.IsOpen(context.ActiveWindow));
            return required == null && context.Kind != RouteRequestKind.Input || windows.IsOpen(required);
        }

        public static bool IsHigherPriority(ActionRequest request, RouteCandidate candidate,
            ActionRequest bestRequest, RouteCandidate best)
        {
            if (candidate.Priority != best.Priority) return candidate.Priority > best.Priority;
            if (request.RequestId != bestRequest.RequestId) return request.RequestId > bestRequest.RequestId;
            return candidate.RouteOrder < best.RouteOrder;
        }
    }
}
