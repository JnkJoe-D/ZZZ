// 提炼来源：Assets/GameClient/1_GamePlay/Action/Route/RouteWindowProcesser.cs 的 BufferRouteWindowProcesser。
using System;
using System.Collections.Generic;
using ATEditor;

namespace ActionSystem
{
    /// <summary>保留窗口内捕获、自然退出提交、打断只清理的生命周期；不持有业务指令。</summary>
    internal sealed class BufferRouteWindowProcesser
    {
        private readonly BufferRouteWindow _window;
        private readonly List<(ActionRequest Request, RouteCandidate Candidate)> _capture = new();

        public BufferRouteWindowProcesser(BufferRouteWindow window) { _window = window; }

        public void OnEnter() => _capture.Clear();

        public void OnCommandReceived(ActionRequest request)
        {
            // 对应旧 ctx.TryResolve：候选已由通用 Resolver 初评，只收本窗口的条目。
            foreach (var candidate in request.Candidates)
            {
                if (candidate.RequiredWindow is not BufferRouteWindow || !_window.Matches(candidate.RequiredWindow)) continue;
                _capture.Add((request, candidate));
                request.CaptureBuffer();
            }
        }

        public void OnExit(Action<ActionRequest> submit) => Release(true, submit);

        public void OnDisable(Action<ActionRequest> canceled) => Release(false, canceled);

        private void Release(bool naturalExit, Action<ActionRequest> changed)
        {
            // 先清本地集合，再通知外部；回调清理其他窗口不会改变当前遍历。
            var captured = _capture.ToArray();
            _capture.Clear();
            foreach (var capture in captured)
            {
                capture.Request.ReleaseBuffer(capture.Candidate, naturalExit);
                if (!capture.Request.IsCompleted) changed?.Invoke(capture.Request);
            }
            // 与旧版仅提交 best 的区别：全部已捕获候选交给安全点动态重查，再统一排名。
        }

        public void Forget(ActionRequest request)
        {
            for (int i = _capture.Count - 1; i >= 0; i--)
            {
                if (!ReferenceEquals(_capture[i].Request, request)) continue;
                request.ReleaseBuffer(_capture[i].Candidate, false);
                _capture.RemoveAt(i);
            }
        }
    }
}
