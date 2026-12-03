using System;
using ATEditor;

namespace ActionSystem
{
    /// <summary>先准备唯一动作，再按列表顺序执行目标；纯事件路由不创建播放会话。</summary>
    internal sealed class RouteExecutor
    {
        private readonly ATEditorPlaybackAdapter _playback;
        private readonly object _sessionOwner;
        private readonly IServiceProvider _services;
        private readonly Func<ActionSession, bool> _isCurrent;
        private readonly Action<ActionSession, Exception> _failSession;
        internal ActionSession PreparingSession { get; private set; }

        public RouteExecutor(ATEditorPlaybackAdapter playback, object sessionOwner, IServiceProvider services,
            Func<ActionSession, bool> isCurrent, Action<ActionSession, Exception> failSession)
        { _playback = playback; _sessionOwner = sessionOwner; _services = services; _isCurrent = isCurrent; _failSession = failSession; }

        public ActionExecutionResult Execute(ActionRequest request, RouteCandidate candidate,
            in RouteEvaluationContext evaluation, out ActionSession session)
        {
            session = null;
            var targets = candidate.CollectExecutableTargets(request.SourceSession);
            if (targets.Count == 0)
                return new ActionExecutionResult(request, ActionExecutionStatus.Rejected,
                    reason: "执行目标配额已全部耗尽。", candidate: candidate);
            var action = candidate.GetExecutableAction(request.SourceSession);
            var targetSession = action != null
                ? new ActionSession(_sessionOwner, action, request.SourceSession.Action) : null;
            session = targetSession;
            PreparingSession = targetSession;
            ActionDirector.PreparedPlayback prepared = null;
            try
            {
                if (targetSession != null)
                {
                    var time = request.StartTimeOverride.HasValue
                        ? new TimelineTimeParameters(request.StartTimeOverride.Value, candidate.Time.Speed)
                        : candidate.Time;
                    prepared = _playback.Prepare(new TimelinePlaybackRequest(targetSession.Timeline,
                        candidate.Transition, time, targetSession));
                    if (prepared == null)
                    {
                        targetSession.State = ActionSessionState.Rejected;
                        return new ActionExecutionResult(request, ActionExecutionStatus.Rejected, targetSession,
                            "目标播放准备未成功。", candidate);
                    }
                }
                var context = new RouteExecutionContext(request, candidate, targetSession, _services,
                    prepared != null ? () => prepared.Start() : null);
                bool IsValidPlayback() => targetSession == null ? _isCurrent(request.SourceSession) :
                    context.ActionStarted ? _isCurrent(targetSession) : prepared.IsReady;

                if (!IsValidPlayback())
                    return new ActionExecutionResult(request, ActionExecutionStatus.Canceled, targetSession,
                        "提交前播放已被其他操作替换。", candidate);
                // Prepare 可能触发旧会话回调；费用/标记检查须在这之后再读取当前服务状态。
                if (!candidate.CanCommit(evaluation))
                    return new ActionExecutionResult(request, ActionExecutionStatus.Rejected, targetSession,
                        "播放准备后提交操作条件已失效，尚未提交任何操作。", candidate);
                foreach (var operation in candidate.CommitOperations)
                {
                    if (!IsValidPlayback())
                        return new ActionExecutionResult(request, ActionExecutionStatus.Canceled, targetSession,
                            "提交操作期间播放已被其他操作替换。", candidate);
                    // 前项可能改变后项所需状态；已开始提交后的失败按约定报错，不自动补偿。
                    if (!operation.CanCommit(evaluation, action))
                        throw new InvalidOperationException("提交操作执行过程中所需状态已失效。");
                    operation.Commit(context);
                }
                foreach (var target in targets)
                {
                    if (!request.SourceSession.CanExecuteTarget(candidate.SourceRoute, target)) continue;
                    if (!IsValidPlayback())
                        return new ActionExecutionResult(request, ActionExecutionStatus.Canceled, targetSession,
                            "目标执行期间会话已被其他操作替换。", candidate);
                    if (!target.CanExecute(evaluation))
                        return new ActionExecutionResult(request, ActionExecutionStatus.Canceled, targetSession,
                            "前序操作或目标执行后，后续目标能力已失效。", candidate);
                    target.Execute(context);
                    if (target is ActionRouteTarget && !context.ActionStarted)
                        return new ActionExecutionResult(request, ActionExecutionStatus.Canceled, targetSession,
                            "准备的目标播放已失效。", candidate);
                    request.SourceSession.RecordTarget(candidate.SourceRoute, target);
                    // 纯事件的最后一个目标可以同步切人并替换来源。后续目标在执行前各自检查会话。
                    if (targetSession != null && !IsValidPlayback())
                        return new ActionExecutionResult(request, ActionExecutionStatus.Canceled, targetSession,
                            "目标已执行，但播放被回调替换；后续目标不再执行。", candidate);
                }
                return new ActionExecutionResult(request, targetSession == null ? ActionExecutionStatus.Executed :
                    ActionExecutionStatus.Started, targetSession, candidate: candidate);
            }
            catch (Exception error)
            {
                if (targetSession != null)
                {
                    // 只清理本次仍拥有的播放，不能停止回调另行创建的新会话。
                    targetSession.Error = error;
                    if (prepared?.IsReady == true || _isCurrent(targetSession)) _playback.Stop();
                    _failSession(targetSession, error);
                }
                throw;
            }
            finally { prepared?.Dispose(); PreparingSession = null; }
        }
    }
}
