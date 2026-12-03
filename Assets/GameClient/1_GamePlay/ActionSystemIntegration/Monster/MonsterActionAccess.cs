using System;
using System.Collections.Generic;
using System.Linq;
using AS = global::ActionSystem;

namespace Game.GamePlay.ActionSystemIntegration.Monster
{
    /// <summary>每次出池独立的 AI／FSM 动作端口；实际播放、路由和资源仍归 Player／Host。</summary>
    public sealed class MonsterActionAccess : IMonsterActionAccess, IDisposable
    {
        private sealed class Ticket
        {
            public MonsterActionRequest Value;
            public ActionEventInfo Callbacks;
            public AS.ActionSession Session;
        }
        private readonly ActorActionBridge _bridge;
        private readonly Dictionary<long, Ticket> _requests = new();
        private readonly Dictionary<AS.ActionConfigAsset, MonsterActionRequest> _latest = new();
        private bool _disposed;
        public bool IsReady => !_disposed && _bridge.IsReady;

        public MonsterActionAccess(ActorActionBridge bridge)
        {
            _bridge = bridge;
            _bridge.SessionEnded += Ended;
        }

        public AS.ActionConfigAsset CurrentPlayingAction
        {
            get
            {
                if (!IsReady) return null;
                var session = _bridge.Player.Controller.CurrentSession;
                return session != null && (session.State == AS.ActionSessionState.Playing || session.State == AS.ActionSessionState.Paused) ? session.Action : null;
            }
        }

        public MonsterActionRequest Request(AS.ActionConfigAsset action, ActionEventInfo callbacks = null, float startTime = 0f)
        {
            var ticket = new Ticket { Value = new MonsterActionRequest { Action = action, State = MonsterActionState.Pending }, Callbacks = callbacks };
            if (!IsReady) { ticket.Value.State = MonsterActionState.Rejected; ticket.Value.Reason = "怪物动作端口未就绪。"; return ticket.Value; }
            if (action != null)
            {
                if (_latest.TryGetValue(action, out var previous) && previous.IsTerminal) _requests.Remove(previous.RequestId);
                _latest[action] = ticket.Value;
            }
            var submitted = _bridge.RequestAction(action, request => Executed(ticket, request), startTime);
            ticket.Value.RequestId = submitted.RequestId;
            ticket.Value.Accepted = submitted.Accepted;
            ticket.Value.Reason = submitted.Reason;
            if (!submitted.Accepted) ticket.Value.State = MonsterActionState.Rejected;
            else if (!ticket.Value.IsTerminal || ReferenceEquals(Latest(ticket), ticket.Value)) _requests[submitted.RequestId] = ticket;
            return ticket.Value;
        }
        public MonsterActionRequest LastRequestFor(AS.ActionConfigAsset action) => action != null && _latest.TryGetValue(action, out var request) ? request : null;
        private MonsterActionRequest Latest(Ticket ticket) => LastRequestFor(ticket.Value.Action);



        private void Executed(Ticket ticket, ActorActionRequest request)
        {
            if (_disposed) return;
            ticket.Value.RequestId = request.RequestId;
            ticket.Value.Reason = request.Reason;
            if (request.Execution?.Status != AS.ActionExecutionStatus.Started)
            {
                ticket.Value.State = request.Execution?.Status == AS.ActionExecutionStatus.Failed
                    ? MonsterActionState.Failed : MonsterActionState.Rejected;
                if (!ReferenceEquals(Latest(ticket), ticket.Value)) _requests.Remove(ticket.Value.RequestId);
                return;
            }
            ticket.Session = request.Session;
            ticket.Value.PlaybackId = request.Session.PlaybackId;
            ticket.Value.State = MonsterActionState.Playing;
            ticket.Callbacks?.OnActionStart?.Invoke();
            if (!_disposed) FinishIfEnded(ticket);
        }

        private void Ended(AS.ActionSession session)
        {
            foreach (var ticket in _requests.Values.ToArray())
                if (ReferenceEquals(ticket.Session, session)) FinishIfEnded(ticket);
        }

        private void FinishIfEnded(Ticket ticket)
        {
            if (ticket.Value.State != MonsterActionState.Playing || ticket.Session == null) return;
            switch (ticket.Session.State)
            {
                case AS.ActionSessionState.Completed:
                    ticket.Value.State = MonsterActionState.Completed;
                    ticket.Callbacks?.OnActionComplete?.Invoke();
                    break;
                case AS.ActionSessionState.Interrupted:
                case AS.ActionSessionState.Failed:
                    ticket.Value.State = ticket.Session.State == AS.ActionSessionState.Failed ? MonsterActionState.Failed : MonsterActionState.Interrupted;
                    ticket.Callbacks?.OnActionInterrupt?.Invoke();
                    break;
            }
            if (ticket.Value.IsTerminal && !ReferenceEquals(Latest(ticket), ticket.Value))
                _requests.Remove(ticket.Value.RequestId);
        }

        public MonsterActionRequest FindRequest(long requestId) => _requests.TryGetValue(requestId, out var ticket) ? ticket.Value : null;
        public bool IsPlayingRequest(MonsterActionRequest request) => !_disposed && request?.State == MonsterActionState.Playing &&
            _requests.TryGetValue(request.RequestId, out var ticket) && ReferenceEquals(ticket.Value, request) &&
            ReferenceEquals(_bridge.Player.Controller?.CurrentSession, ticket.Session);

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            _bridge.SessionEnded -= Ended;
            foreach (var ticket in _requests.Values)
                if (!ticket.Value.IsTerminal) ticket.Value.State = MonsterActionState.Interrupted;
            _requests.Clear(); _latest.Clear();
        }
    }
}
