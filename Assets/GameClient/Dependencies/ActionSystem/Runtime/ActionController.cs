using System;
using System.Collections.Generic;
using ATEditor;

namespace ActionSystem
{
    /// <summary>动作系统对外入口；窗口和播放由内部组件负责。</summary>
    public sealed class ActionController : IDisposable
    {
        private readonly ATEditorPlaybackAdapter _playback;
        private readonly object _sessionOwner = new();
        private readonly RouteWindowRouter _windows = new();
        private readonly RouteArbitrator _arbitrator = new();
        private readonly Dictionary<long, ActionRequest> _requests = new();
        private readonly RouteExecutor _executor;
        private readonly IServiceProvider _services;
        private long _nextRequestId;
        private long _playbackRevision;
        private bool _isAdvancing;
        private bool _isResolving;
        private bool _isChangingPlayback;
        private ActionSession _preparingSession;
        private ActionConfigAsset _lastStartedAction;
        private ActionRequest _executingRequest;
        private bool _bufferResolutionPending;
        private readonly Queue<(ActionSession Source, RouteWindow Window, RouteSingleModifierCheckTiming Timing)> _automaticSignals = new();
        private readonly Queue<ActionSession> _pendingCompletions = new();
        private bool _disposed;

        public ActionSession CurrentSession { get; private set; }
        /// <summary>替代旧实体配置 ActionRoot，由宿主装配；未指定时 Default 完成后保持空闲。</summary>
        public ActionConfigAsset DefaultAction { get; set; }
        public float CurrentTime => _playback.CurrentTime;
        public bool IsDisposed => _disposed;
        public bool IsPlaying => _playback.IsPlaying;
        public bool IsPaused => _playback.IsPaused;
        public InputState Inputs { get; } = new();
        public event Action<ActionSession> Started;
        public event Action<ActionSession> Completed;
        public event Action<ActionSession> Interrupted;
        public event Action<ActionSession> Failed;
        public event Action<ActionExecutionResult> RequestExecuted;
        /// <summary>胜出候选进入执行前通知观察者，保留执行目标可能触发嵌套路由时的先后次序。</summary>
        internal event Action<ActionRequest, RouteCandidate, float> RequestExecuting;

        /// <summary>Controller 拥有传入适配器，Dispose 时释放它；一个 Director 只能交给一个 Controller。</summary>
        public ActionController(ATEditorPlaybackAdapter playback, IServiceProvider services = null)
        {
            _playback = playback ?? throw new ArgumentNullException(nameof(playback));
            _services = services;
            _executor = new RouteExecutor(playback, _sessionOwner, services,
                CanResolveSource, FailSession);
            _playback.PlaybackChanged += HandlePlayback;
            _playback.BindRouteWindows(_windows);
            _windows.BufferReleased += request =>
            {
                if (request.IsCompleted) return;
                // 这里只排队，不在 Runner 的退出/注销回调内切换动作或通知业务。
                _arbitrator.Submit(request);
                _bufferResolutionPending = true;
            };
            _windows.AutomaticWindow += (window, timing) =>
            {
                var source = _preparingSession ?? _executor.PreparingSession ?? CurrentSession;
                if (source != null) _automaticSignals.Enqueue((source, window.Clone(), timing));
            };
        }

        /// <summary>
        /// 直接播放明确指定的动作，不受普通输入窗口限制。
        /// 缺少动作/时间轴时返回 null；其他拒绝可通过会话 State 查看。启动异常通知后继续抛给调用者。
        /// </summary>
        public ActionSession ForcePlay(ActionConfigAsset action,
            TimelineTransitionParameters transition = null, TimelineTimeParameters time = null)
            => ForcePlay(action, transition, time, _lastStartedAction);

        // 回滚到旧实例时，继承来源属于该实例，不能取刚被否决的预测动作。
        internal ActionSession ForcePlay(ActionConfigAsset action, TimelineTransitionParameters transition,
            TimelineTimeParameters time, ActionConfigAsset previousAction)
        {
            if (_disposed || action == null || action.Timeline == null) return null;
            var session = new ActionSession(_sessionOwner, action, previousAction);
            if (!_playback.IsActionReady(action))
            {
                session.State = ActionSessionState.Rejected;
                session.Error = new InvalidOperationException("目标动作尚未准备，请先调用 Host.PreloadAsync：" + action.name);
                return session;
            }
            ++_playbackRevision;
            SuppressPendingCompletion();

            PlaySession(session, transition, time);
            return session;
        }

        private void PlaySession(ActionSession session,
            TimelineTransitionParameters transition, TimelineTimeParameters time)
        {
            var request = new TimelinePlaybackRequest(session.Timeline, transition, time, session);
            var wasChangingPlayback = _isChangingPlayback;
            var wasPreparing = _preparingSession;
            _preparingSession = session;
            _isChangingPlayback = true;
            try
            {
                if (!_playback.Play(request) && session.State == ActionSessionState.Preparing)
                    session.State = ActionSessionState.Rejected;
            }
            catch (Exception error)
            {
                // Prepare 尚未建立目标上下文就失败时，后端还不能发出该目标的通知。
                if (session.State == ActionSessionState.Preparing)
                {
                    session.State = ActionSessionState.Failed;
                    session.Error = error;
                    Failed?.Invoke(session);
                }
                throw;
            }
            finally { _isChangingPlayback = wasChangingPlayback; _preparingSession = wasPreparing; }
        }

        /// <summary>显式回到宿主根动作；保留最近源动作到根动作的过渡表，不恢复输入控制权。</summary>
        public ActionSession PlayDefaultAction()
        {
            if (_disposed || DefaultAction == null) return null;
            TimelineTimeParameters time = null;
            TimelineTransitionParameters transition = null;
            _lastStartedAction?.TransitionTable.Resolve(DefaultAction, out time, out transition);
            return ForcePlay(DefaultAction, transition, time);
        }

        /// <summary>接收不等于执行。Immediate 在安全点触发裁决，Deferred 等待下一次 Tick。</summary>
        public ActionSubmission SubmitInput(InputSignal input) => SubmitInput(input, null);

        // 在立即裁决前附上来源，关闭输入时才能准确撤销尚未执行的候选。
        internal ActionSubmission SubmitInput(InputSignal input, object inputOwner)
        {
            if (_disposed || input.Definition == null)
                return new ActionSubmission(++_nextRequestId, false, "Controller 已释放或缺少语义输入定义。");
            Inputs.Record(input);
            return Submit(new RouteEvaluationContext(CurrentSession, input, Inputs, _services, _windows.IsOpen), inputOwner);
        }

        /// <summary>startTime 仅覆盖本次目标起点，null 沿用过渡表，0 可显式要求从头播放。</summary>
        public ActionSubmission RequestAction(ActionConfigAsset action, float? startTime = null) => action == null
            ? new ActionSubmission(++_nextRequestId, false, "缺少请求动作。")
            : Submit(new RouteEvaluationContext(CurrentSession, default, Inputs, _services, _windows.IsOpen,
                RouteRequestKind.DirectAsset, requestedAction: action, startTimeOverride: startTime));

        public ActionSubmission SignalEvent(EventDefinition definition, float? startTime = null) => definition == null
            ? new ActionSubmission(++_nextRequestId, false, "缺少事件定义。")
            : Submit(new RouteEvaluationContext(CurrentSession, default, Inputs, _services, _windows.IsOpen,
                RouteRequestKind.SystemEvent, signalEvent: definition, startTimeOverride: startTime));

        /// <summary>只读准入查询，不接收请求、不扣费、不执行目标；执行时仍重新裁决。</summary>
        public bool CanSignalEvent(EventDefinition definition, out string reason)
        {
            if (_disposed || definition == null || !IsPlaying || !CanResolveSource(CurrentSession))
            { reason = "没有可用事件或播放会话。"; return false; }
            var context = new RouteEvaluationContext(CurrentSession, default, Inputs, _services, _windows.IsOpen,
                RouteRequestKind.SystemEvent, signalEvent: definition);
            bool allowed = RouteResolver.Collect(context, _windows).Count > 0;
            reason = allowed ? null : "没有满足窗口、条件、目标能力及费用要求的事件路由。";
            return allowed;
        }

        private ActionSubmission Submit(in RouteEvaluationContext context, object inputOwner = null)
        {
            var id = ++_nextRequestId;
            if (context.StartTimeOverride is float start &&
                (float.IsNaN(start) || float.IsInfinity(start) || start < 0f))
                return new ActionSubmission(id, false, "请求起点必须是有限的非负秒数。");
            if (_disposed || !CanResolveSource(context.SourceSession) ||
                !IsPlaying && context.Kind != RouteRequestKind.Automatic)
                return new ActionSubmission(id, false, "没有可接受此请求的播放会话。");
            var candidates = RouteResolver.Collect(context, _windows);
            if (candidates.Count == 0)
                return new ActionSubmission(id, false, "没有满足触发、窗口、条件、目标能力和执行配额的路由。");
            var request = new ActionRequest(id, context, candidates, inputOwner);
            _requests.Add(id, request);
            _windows.Capture(request);
            if (request.HasReadyCandidates) _arbitrator.Submit(request);
            if (!_isAdvancing && !_isResolving && !_isChangingPlayback && _arbitrator.HasImmediateCandidate(CanExecute))
                ResolvePendingRequests();
            return new ActionSubmission(id, true);
        }

        private RouteEvaluationContext EvaluationContext(ActionRequest request, RouteCandidate candidate) =>
            new RouteEvaluationContext(request.SourceSession, request.Input, Inputs, _services, _windows.IsOpen,
                request.Kind, request.RequestedAction, request.Event,
                request.IsReleasedBufferCandidate(candidate) ? candidate.RequiredWindow : request.ActiveWindow,
                request.IsReleasedBufferCandidate(candidate) ? RouteSingleModifierCheckTiming.OnWindowExit : request.Timing,
                request.StartTimeOverride);

        private bool HasWindow(ActionRequest request, RouteCandidate candidate) =>
            request.IsReady(candidate) && (request.IsReleasedBufferCandidate(candidate) ||
                RouteResolver.IsWindowAllowed(EvaluationContext(request, candidate), candidate.RequiredWindow, _windows));

        private void CollectAutomaticSignals()
        {
            var count = _automaticSignals.Count;
            for (var i = 0; i < count; i++)
            {
                var signal = _automaticSignals.Dequeue();
                if (!CanResolveSource(signal.Source)) continue;
                Submit(new RouteEvaluationContext(signal.Source, default, Inputs, _services, _windows.IsOpen,
                    RouteRequestKind.Automatic, activeWindow: signal.Window, timing: signal.Timing));
            }
        }

        public void Tick(float deltaTime)
        {
            if (_disposed || _isAdvancing || _isResolving || _isChangingPlayback) return;
            if (float.IsNaN(deltaTime) || float.IsInfinity(deltaTime) || deltaTime < 0f)
                throw new ArgumentOutOfRangeException(nameof(deltaTime));
            _isAdvancing = true;
            bool successful = false;
            try
            {
                // 先收集已到达的自动窗口信号，再处理当前逻辑边界的请求。
                CollectAutomaticSignals();
                ResolvePendingRequests();
                if (!_disposed) AdvancePlayback(deltaTime);
                if (!_disposed) CollectAutomaticSignals();
                // 片段回调中的 Immediate 也不能嵌套修改 Runner，退出调度后再应用一次。
                if (!_disposed && (_bufferResolutionPending || _pendingCompletions.Count > 0 ||
                    _arbitrator.HasImmediateCandidate(CanExecute)))
                    ResolvePendingRequests();
                successful = true;
            }
            finally
            {
                try { FinishCompletions(successful); }
                finally { _isAdvancing = false; }
            }
        }

        private bool CanResolveSource(ActionSession session) => session != null &&
            CurrentSession == session && (IsPlaying || session.CompletionPending);

        // 提炼来源：旧 CheckEarlyCompleteActionTransition。仅 CompleteAction 使用 EndTime。
        private void AdvancePlayback(float deltaTime)
        {
            var source = CurrentSession;
            if (source == null || !IsPlaying) return;
            var action = source.Action;
            var transition = action.CompleteMode == ActionCompleteMode.TransitToAction && action.CompleteAction != null
                ? action.GetTransition(action.CompleteAction) : null;
            bool early = transition != null && transition.HasEndTime && action.CompleteAction.Timeline != null &&
                !float.IsNaN(transition.EndTime) && !float.IsInfinity(transition.EndTime);
            float exitTime = early ? Math.Max(0f, transition.EndTime) : 0f;
            early &= exitTime < source.Timeline.Duration;
            float step = deltaTime;
            bool reachesExit = early && CurrentTime >= exitTime;
            if (early && !reachesExit && _playback.Speed > 0f)
            {
                float toExit = (exitTime - CurrentTime) / _playback.Speed;
                reachesExit = deltaTime >= toExit;
                if (reachesExit) step = toExit;
            }
            if (reachesExit && CurrentTime >= exitTime) step = 0f;
            _playback.Tick(step);
            if (!reachesExit || CurrentSession != source || !IsPlaying) return;
            CollectAutomaticSignals();
            ResolvePendingRequests();
            if (!_disposed && CurrentSession == source && IsPlaying)
                PlayCompletionAction(source, action.CompleteAction);
            // 与既有切换一致：新动作从配置切入点开始，本 Tick 不继续推进新会话。
        }

        private void SuppressPendingCompletion()
        {
            if (CurrentSession?.CompletionPending != true) return;
            CurrentSession.CompletionPending = false;
            CurrentSession.CompletionRouteHandled = true;
            CurrentSession = null;
        }

        // 提炼来源：旧 HandleActionComplete，先处理到期候选，再执行配置的完成策略。
        private void FinishCompletions(bool allowTransitions)
        {
            int count = _pendingCompletions.Count;
            for (int i = 0; i < count && !_disposed; i++)
            {
                var source = _pendingCompletions.Dequeue();
                bool applyPolicy = source.CompletionPending && CurrentSession == source && !source.CompletionRouteHandled;
                source.CompletionPending = false;
                if (CurrentSession == source) CurrentSession = null;
                long revision = _playbackRevision;
                CancelRequests(source, "来源动作已完成，剩余候选已取消。");
                Completed?.Invoke(source);
                // 回调中的 ForcePlay/Stop 优先，不能用旧完成策略覆盖它。
                if (!allowTransitions || !applyPolicy || _disposed || CurrentSession != null || revision != _playbackRevision) continue;
                if (source.Action.CompleteMode == ActionCompleteMode.Stay) continue;
                var target = source.Action.CompleteMode == ActionCompleteMode.TransitToAction && source.Action.CompleteAction != null
                    ? source.Action.CompleteAction : DefaultAction;
                PlayCompletionAction(source, target);
            }
            // 完成回调/后续动作再次完成时，留待下次 Tick；不递归排空零时长动作链。
        }

        private void PlayCompletionAction(ActionSession source, ActionConfigAsset target)
        {
            if (target == null || _disposed) return;
            var next = new ActionSession(_sessionOwner, target, source.Action)
            {
                CompletionSourceTime = IsPlaying ? CurrentTime : source.Timeline.Duration
            };
            if (target.Timeline == null)
            {
                next.State = ActionSessionState.Failed;
                next.Error = new InvalidOperationException("完成流转的目标动作缺少时间轴。");
                Failed?.Invoke(next);
                return;
            }
            try
            {
                source.Action.TransitionTable.Resolve(target, out var time, out var transition);
                PlaySession(next, transition, time);
            }
            catch (Exception error)
            {
                if (next.State != ActionSessionState.Failed) FailSession(next, error);
                throw;
            }
        }

        private bool CanExecute(ActionRequest request, RouteCandidate candidate)
        {
            return !request.IsCompleted && CanResolveSource(request.SourceSession) &&
                HasWindow(request, candidate) && candidate.CanExecute(EvaluationContext(request, candidate));
        }

        private void ResolvePendingRequests()
        {
            if (_disposed || _isResolving) return;
            _isResolving = true;
            try
            {
                _bufferResolutionPending = false;
                var batch = _arbitrator.TakeBatch();
                RouteArbitrator.TryResolveBest(batch, CanExecute, out var winner, out var candidate);
                var unselected = new List<ActionExecutionResult>(batch.Length);
                foreach (var request in batch)
                {
                    if (request == winner || request.IsCompleted) continue;
                    var hasWindow = false;
                    var hasValid = false;
                    foreach (var other in request.Candidates)
                    {
                        hasWindow |= HasWindow(request, other);
                        hasValid |= CanExecute(request, other);
                    }
                    var sourceActive = CanResolveSource(request.SourceSession);
                    // 本次已退出的候选失效，但同一请求仍被其他窗口持有时继续等它们。
                    if (sourceActive && !hasValid && request.HasPendingBuffers) continue;
                    var status = hasValid ? ActionExecutionStatus.Superseded :
                        sourceActive && hasWindow ? ActionExecutionStatus.Rejected : ActionExecutionStatus.Canceled;
                    var reason = hasValid ? "本批其他请求按优先级与提交顺序胜出。" :
                        sourceActive && hasWindow ? "候选条件或目标能力已失效。" : "来源动作、播放状态或窗口已失效。";
                    var result = new ActionExecutionResult(request, status, reason: reason);
                    // 先确认本批终态，再开始胜出动作，避免旧会话中断把 Superseded 重报为 Canceled。
                    if (CompleteRequest(result, false)) unselected.Add(result);
                }
                try
                {
                    if (winner != null) ExecuteRequest(winner, candidate);
                }
                finally
                {
                    foreach (var result in unselected) RequestExecuted?.Invoke(result);
                }
            }
            finally { _isResolving = false; }
        }

        private void ExecuteRequest(ActionRequest request, RouteCandidate candidate)
        {
            if (!CanExecute(request, candidate))
            {
                CompleteRequest(new ActionExecutionResult(request, ActionExecutionStatus.Canceled,
                    reason: "候选在执行前已失效。", candidate: candidate));
                return;
            }
            ActionSession session = null;
            ActionExecutionResult result;
            _executingRequest = request;
            if (request.SourceSession.CompletionPending) request.SourceSession.CompletionRouteHandled = true;
            try
            {
                RequestExecuting?.Invoke(request, candidate, CurrentTime);
                result = _executor.Execute(request, candidate, EvaluationContext(request, candidate), out session);
            }
            catch (Exception error)
            {
                CompleteRequest(new ActionExecutionResult(request, ActionExecutionStatus.Failed, session,
                    candidate: candidate, error: error));
                throw;
            }
            finally { _executingRequest = null; }
            CompleteRequest(result);
        }

        private bool CompleteRequest(ActionExecutionResult result, bool notify = true)
        {
            var request = result.Request;
            if (!_requests.Remove(request.RequestId)) return false;
            request.IsCompleted = true;
            _arbitrator.Remove(request);
            _windows.Forget(request);
            if (notify) RequestExecuted?.Invoke(result);
            return true;
        }

        /// <summary>持续输入改变按住状态时撤销同组旧请求，包括尚未出窗的预输入。离散按键不主动调用。</summary>
        internal void CancelPendingIntent(InputDefinition input, EventDefinition[] relatedEvents)
        {
            if (_disposed || input == null || _requests.Count == 0) return;
            List<ActionRequest> stale = null;
            foreach (var request in _requests.Values)
            {
                if (request == _executingRequest) continue;
                if ((request.Kind == RouteRequestKind.Input && request.Input.Definition == input) ||
                    (request.Kind == RouteRequestKind.SystemEvent && Array.IndexOf(relatedEvents, request.Event) >= 0))
                    (stale ??= new List<ActionRequest>()).Add(request);
            }
            if (stale == null) return;
            // 先移除整个旧批次，再通知。回调可以提交新请求或触发立即裁决。
            foreach (var request in stale)
                CompleteRequest(new ActionExecutionResult(request, ActionExecutionStatus.Canceled), false);
            foreach (var request in stale)
                RequestExecuted?.Invoke(new ActionExecutionResult(request, ActionExecutionStatus.Canceled,
                    reason: "持续输入状态已改变，旧请求已撤销。"));
        }

        internal bool HasPendingEvent(EventDefinition definition)
        {
            foreach (var request in _requests.Values)
                if (request.SourceSession == CurrentSession && request.Event == definition) return true;
            return false;
        }

        /// <summary>仅取消此输入来源的待执行请求；已经开始的执行和其他请求不受影响。</summary>
        internal void CancelInputRequests(object inputOwner)
        {
            if (_disposed || inputOwner == null) return;
            var requests = new List<ActionRequest>(_requests.Values);
            foreach (var request in requests)
            {
                if (request == _executingRequest || request.Kind != RouteRequestKind.Input ||
                    !ReferenceEquals(request.InputOwner, inputOwner)) continue;
                CompleteRequest(new ActionExecutionResult(request, ActionExecutionStatus.Canceled,
                    reason: "输入来源已关闭，尚未执行的输入请求已取消。"));
            }
        }

        private void CancelRequests(ActionSession source, string reason)
        {
            var requests = new List<ActionRequest>(_requests.Values);
            foreach (var request in requests)
            {
                if (request == _executingRequest || source != null && request.SourceSession != source) continue;
                CompleteRequest(new ActionExecutionResult(request, ActionExecutionStatus.Canceled, reason: reason));
            }
        }

        private void FailSession(ActionSession session, Exception error)
        {
            if (session.State == ActionSessionState.Failed) return;
            session.Error = error;
            session.State = ActionSessionState.Failed;
            if (CurrentSession == session) CurrentSession = null;
            CancelRequests(session, "来源动作失败，缓冲与候选已取消。");
            Failed?.Invoke(session);
        }

        public void SetPresentationTimeScale(float scale)
        {
            if (!_disposed) _playback.SetPresentationTimeScale(scale);
        }

        public void Pause()
        {
            if (_disposed) return;
            _playback.Pause();
            if (CurrentSession != null && _playback.IsPaused)
                CurrentSession.State = ActionSessionState.Paused;
        }

        public void Resume()
        {
            if (_disposed) return;
            _playback.Resume();
            if (CurrentSession != null && _playback.IsPlaying)
                CurrentSession.State = ActionSessionState.Playing;
        }

        public void Stop()
        {
            if (_disposed) return;
            ++_playbackRevision;
            var source = CurrentSession;
            SuppressPendingCompletion();
            _playback.Stop();
            if (source != null) CancelRequests(source, "来源动作已停止。");
        }

        private void HandlePlayback(TimelinePlaybackEvent notification)
        {
            if (notification.Metadata is not ActionSession session || session.OwnerToken != _sessionOwner) return;
            session.PlaybackId = notification.PlaybackId;
            switch (notification.Phase)
            {
                case TimelinePlaybackPhase.Started:
                    ++_playbackRevision;
                    session.State = ActionSessionState.Playing;
                    session.StartedAt = UnityEngine.Time.timeAsDouble;
                    session.StartedAtRealtime = UnityEngine.Time.realtimeSinceStartupAsDouble;
                    _lastStartedAction = session.Action;
                    CurrentSession = session;
                    Started?.Invoke(session);
                    break;
                case TimelinePlaybackPhase.Completed:
                    session.State = ActionSessionState.Completed;
                    session.CompletionPending = true;
                    _pendingCompletions.Enqueue(session);
                    break;
                case TimelinePlaybackPhase.Interrupted:
                    if (session.Error != null) { FailSession(session, session.Error); break; }
                    session.State = ActionSessionState.Interrupted;
                    if (CurrentSession == session) CurrentSession = null;
                    CancelRequests(session, "来源动作已打断，缓冲与候选已取消。");
                    Interrupted?.Invoke(session);
                    break;
                case TimelinePlaybackPhase.Failed:
                    session.State = ActionSessionState.Failed;
                    session.Error = notification.Error;
                    if (CurrentSession == session) CurrentSession = null;
                    CancelRequests(session, "来源动作失败，缓冲与候选已取消。");
                    Failed?.Invoke(session);
                    break;
            }
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            try { _playback.Dispose(); }
            finally
            {
                _playback.PlaybackChanged -= HandlePlayback;
                CurrentSession = null;
                _lastStartedAction = null;
                _windows.Clear();
                Inputs.Clear();
                _automaticSignals.Clear();
                _pendingCompletions.Clear();
                CancelRequests(null, "Controller 已释放。");
                _arbitrator.TakeBatch();
            }
        }
    }
}
