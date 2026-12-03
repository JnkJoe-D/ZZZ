using System;
using System.Collections.Generic;

namespace ActionSystem
{
    /// <summary>实例候选池；一次取出一个固定批次，回调提交不会进入正在执行的批次。</summary>
    internal sealed class RouteArbitrator
    {
        private readonly List<ActionRequest> _pending = new List<ActionRequest>();

        public bool HasImmediateCandidate(Func<ActionRequest, RouteCandidate, bool> canExecute)
        {
            foreach (var request in _pending)
                foreach (var candidate in request.Candidates)
                    if (candidate.ArbitrationTiming == RouteArbitrationTiming.Immediate &&
                        canExecute(request, candidate)) return true;
            return false;
        }

        public void Submit(ActionRequest request)
        {
            if (!request.IsCompleted && !_pending.Contains(request)) _pending.Add(request);
        }

        public void Remove(ActionRequest request) => _pending.Remove(request);

        public ActionRequest[] TakeBatch()
        {
            var batch = _pending.ToArray();
            _pending.Clear();
            return batch;
        }

        public static bool TryResolveBest(ActionRequest[] batch,
            Func<ActionRequest, RouteCandidate, bool> canExecute,
            out ActionRequest bestRequest, out RouteCandidate best)
        {
            bestRequest = null;
            best = null;
            foreach (var request in batch)
            {
                foreach (var candidate in request.Candidates)
                {
                    if (!canExecute(request, candidate)) continue;
                    if (best == null || RouteResolver.IsHigherPriority(request, candidate, bestRequest, best))
                    {
                        bestRequest = request;
                        best = candidate;
                    }
                }
            }
            return best != null;
        }
    }
}
