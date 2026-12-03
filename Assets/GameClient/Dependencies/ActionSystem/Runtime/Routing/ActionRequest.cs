using System;
using System.Collections.Generic;

namespace ActionSystem
{
    /// <summary>一次已接收的路由请求；事实与参数保存快照，缓冲资格是本请求的实例状态。</summary>
    public sealed class ActionRequest
    {
        public long RequestId { get; }
        public InputSignal Input { get; }
        internal object InputOwner { get; }
        public RouteRequestKind Kind { get; }
        public ActionConfigAsset RequestedAction { get; }
        public EventDefinition Event { get; }
        public float? StartTimeOverride { get; }
        public ATEditor.RouteWindow ActiveWindow { get; }
        public RouteSingleModifierCheckTiming Timing { get; }
        public ActionSession SourceSession { get; }
        public IReadOnlyList<RouteCandidate> Candidates { get; }
        private readonly HashSet<RouteCandidate> _releasedBufferCandidates = new();
        private int _pendingCaptures;
        internal bool HasPendingBuffers => _pendingCaptures > 0;
        internal bool IsCompleted { get; set; }

        internal void CaptureBuffer() => _pendingCaptures++;

        internal void ReleaseBuffer(RouteCandidate candidate, bool naturalExit)
        {
            _pendingCaptures--;
            if (naturalExit && !IsCompleted) _releasedBufferCandidates.Add(candidate);
        }

        internal bool IsReleasedBufferCandidate(RouteCandidate candidate) =>
            _releasedBufferCandidates.Contains(candidate);

        internal bool IsReady(RouteCandidate candidate) =>
            candidate.RequiredWindow is not ATEditor.BufferRouteWindow || IsReleasedBufferCandidate(candidate);

        internal bool HasReadyCandidates
        {
            get
            {
                foreach (var candidate in Candidates)
                    if (IsReady(candidate)) return true;
                return false;
            }
        }

        internal ActionRequest(long requestId, in RouteEvaluationContext context,
            IReadOnlyList<RouteCandidate> candidates, object inputOwner = null)
        {
            RequestId = requestId;
            Input = context.Input;
            InputOwner = inputOwner;
            SourceSession = context.SourceSession;
            Kind = context.Kind;
            RequestedAction = context.RequestedAction;
            Event = context.Event;
            StartTimeOverride = context.StartTimeOverride;
            ActiveWindow = context.ActiveWindow?.Clone();
            Timing = context.Timing;
            Candidates = candidates;
        }
    }

    public readonly struct ActionSubmission
    {
        public long RequestId { get; }
        public bool Accepted { get; }
        public string Reason { get; }

        internal ActionSubmission(long requestId, bool accepted, string reason = null)
        { RequestId = requestId; Accepted = accepted; Reason = reason; }
    }

    public enum ActionExecutionStatus
    {
        Started,
        Rejected,
        Canceled,
        Failed,
        Superseded,
        Executed
    }

    /// <summary>请求的执行结果；Started 之后的正常完成或打断继续由会话事件通知。</summary>
    public readonly struct ActionExecutionResult
    {
        public ActionRequest Request { get; }
        public ActionExecutionStatus Status { get; }
        public ActionSession Session { get; }
        public RouteCandidate Candidate { get; }
        public string Reason { get; }
        public Exception Error { get; }

        internal ActionExecutionResult(ActionRequest request, ActionExecutionStatus status,
            ActionSession session = null, string reason = null, RouteCandidate candidate = null, Exception error = null)
        { Request = request; Status = status; Session = session; Reason = reason; Candidate = candidate; Error = error ?? session?.Error; }
    }
}
