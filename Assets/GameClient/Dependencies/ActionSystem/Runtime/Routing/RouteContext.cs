using System;

namespace ActionSystem
{
    public enum RouteRequestKind { Input, DirectAsset, SystemEvent, Automatic }
    public readonly struct RouteEvaluationContext
    {
        public RouteRequestKind Kind { get; }
        public ActionConfigAsset RequestedAction { get; }
        public EventDefinition Event { get; }
        /// <summary>单次请求的目标起点；null 沿用源动作过渡表。</summary>
        public float? StartTimeOverride { get; }
        public ATEditor.RouteWindow ActiveWindow { get; }
        public RouteSingleModifierCheckTiming Timing { get; }
        private readonly Func<ATEditor.RouteWindow, bool> _windowIsOpen;
        public bool MatchesWindow(ATEditor.RouteWindow required) => required == null ||
            (ActiveWindow != null ? required.Matches(ActiveWindow) : _windowIsOpen?.Invoke(required) == true);
        public ActionSession SourceSession { get; }
        public InputSignal Input { get; }
        public InputState Inputs { get; }
        public IServiceProvider Services { get; }

        internal RouteEvaluationContext(ActionSession source, InputSignal input, InputState inputs,
            IServiceProvider services, Func<ATEditor.RouteWindow, bool> windowIsOpen = null,
            RouteRequestKind kind = RouteRequestKind.Input, ActionConfigAsset requestedAction = null,
            EventDefinition signalEvent = null, ATEditor.RouteWindow activeWindow = null,
            RouteSingleModifierCheckTiming timing = RouteSingleModifierCheckTiming.EveryFrameInWindow,
            float? startTimeOverride = null)
        { SourceSession = source; Input = input; Inputs = inputs; Services = services; _windowIsOpen = windowIsOpen;
          Kind = kind; RequestedAction = requestedAction; Event = signalEvent; ActiveWindow = activeWindow; Timing = timing;
          StartTimeOverride = startTimeOverride; }
    }

    public sealed class RouteExecutionContext
    {
        private readonly Func<bool> _startAction;
        public ActionRequest Request { get; }
        public RouteCandidate Candidate { get; }
        public ActionConfigAsset TargetAction => TargetSession?.Action;
        public ActionSession SourceSession => Request.SourceSession;
        public ActionSession TargetSession { get; }
        public IServiceProvider Services { get; }
        internal bool ActionStarted { get; private set; }

        internal RouteExecutionContext(ActionRequest request, RouteCandidate candidate, ActionSession targetSession,
            IServiceProvider services, Func<bool> startAction)
        { Request = request; Candidate = candidate; TargetSession = targetSession; Services = services; _startAction = startAction; }

        internal void StartAction() => ActionStarted = _startAction != null && _startAction();
    }
}
