using System.Collections.Generic;
using System;
using ATEditor;

namespace ActionSystem
{
    /// <summary>复用 ATEditor 窗口生命周期，实例状态不写回时间轴或动作资产。</summary>
    internal sealed class RouteWindowRouter : IRouteWindowHandler
    {
        private readonly List<RouteWindow> _active = new();
        // RouteWindow 按类型/Tag 实现值相等；此处必须按片段对象身份区分同 Tag 窗口。
        private readonly List<(RouteWindow Window, BufferRouteWindowProcesser Processor)> _buffers = new();
        public event Action<RouteWindow, RouteSingleModifierCheckTiming> AutomaticWindow;
        public event Action<ActionRequest> BufferReleased;

        public void Capture(ActionRequest request)
        {
            foreach (var buffer in _buffers) buffer.Processor.OnCommandReceived(request);
        }

        public void Forget(ActionRequest request)
        {
            foreach (var buffer in _buffers) buffer.Processor.Forget(request);
        }

        public bool IsOpen(RouteWindow required)
        {
            if (required == null) return _active.Exists(window => window is ExecuteRouteWindow);
            if (!required.IsValid) return false;
            foreach (var window in _active)
                if (required.Matches(window)) return true;
            return false;
        }

        internal bool IsOpen(RouteWindowKey key)
        {
            foreach (var window in _active)
                if (key.Equals(new RouteWindowKey(window))) return true;
            return false;
        }

        public void OnWindowEnter(RouteWindow window)
        {
            if (window is not ExecuteRouteWindow && window is not AutoRouteWindow &&
                window is not BufferRouteWindow || !window.IsValid) return;
            foreach (var active in _active)
                if (ReferenceEquals(active, window)) return;
            _active.Add(window);
            if (window is BufferRouteWindow buffer)
            {
                var processor = new BufferRouteWindowProcesser(buffer);
                processor.OnEnter();
                _buffers.Add((window, processor));
            }
            if (window is AutoRouteWindow) AutomaticWindow?.Invoke(window, RouteSingleModifierCheckTiming.OnWindowEnter);
        }

        public void OnWindowProcess(RouteWindow window)
        {
            if (window is AutoRouteWindow) AutomaticWindow?.Invoke(window, RouteSingleModifierCheckTiming.EveryFrameInWindow);
        }
        public void OnWindowExit(RouteWindow window)
        {
            if (!_active.Exists(active => ReferenceEquals(active, window))) return;
            if (window is AutoRouteWindow) AutomaticWindow?.Invoke(window, RouteSingleModifierCheckTiming.OnWindowExit);
            Remove(window);
            ReleaseBuffer(window, true);
        }
        public void OnWindowDisable(RouteWindow window)
        {
            Remove(window);
            ReleaseBuffer(window, false);
        }

        private void ReleaseBuffer(RouteWindow window, bool naturalExit)
        {
            for (int i = 0; i < _buffers.Count; i++)
            {
                if (!ReferenceEquals(_buffers[i].Window, window)) continue;
                var processor = _buffers[i].Processor;
                _buffers.RemoveAt(i);
                if (naturalExit) processor.OnExit(request => BufferReleased?.Invoke(request));
                else processor.OnDisable(request => BufferReleased?.Invoke(request));
                break;
            }
        }

        private void Remove(RouteWindow window)
        {
            // 同 Tag 的两个片段仍是不同实例，退出一个不能关闭另一个。
            for (var i = _active.Count - 1; i >= 0; i--)
                if (ReferenceEquals(_active[i], window)) _active.RemoveAt(i);
        }

        public void Clear()
        {
            _active.Clear();
            var buffers = _buffers.ToArray();
            _buffers.Clear();
            foreach (var buffer in buffers) buffer.Processor.OnDisable(null);
        }
    }
}
