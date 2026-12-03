using System;
using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    /// <summary>以组件菜单逐步驱动隔离资产；不是自动测试，也不接管正式角色输入。</summary>
    [RequireComponent(typeof(ActionDirector))]
    public sealed class BufferSample : MonoBehaviour, IServiceProvider, IActionEventReceiver
    {
        [SerializeField] private ActionConfigAsset _source;
        [SerializeField] private ActionConfigAsset _overlapSource;
        [SerializeField] private ActionConfigAsset _targetAction;
        [SerializeField] private InputDefinition _attack;
        [SerializeField] private InputDefinition _gate;
        [SerializeField] private EventDefinition _signal;
        private ActionController _controller;
        private int _eventCount;

        public object GetService(Type type) => type == typeof(IActionEventReceiver) ? this : null;
        public bool CanReceive(EventDefinition definition) => definition == _signal;
        public void Receive(EventDefinition definition, RouteExecutionContext context) =>
            Debug.Log($"[Buffer] Event #{++_eventCount} request={context.Request.RequestId}", this);

        private void OnEnable()
        {
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()), this);
            _controller.Started += session => Debug.Log($"[Buffer] Started {session.Action.DisplayName}", this);
            _controller.Failed += session => Debug.LogException(session.Error, this);
            _controller.RequestExecuted += result => Debug.Log($"[Buffer] request={result.Request.RequestId}" +
                $" status={result.Status} target={result.Candidate?.TargetAction?.DisplayName} {result.Reason}", this);
        }

        private bool Begin(ActionConfigAsset source, float time = 1.5f)
        {
            if (_controller == null) return false;
            _controller.Stop();
            _controller.Inputs.Clear();
            _eventCount = 0;
            _controller.ForcePlay(source);
            _controller.Tick(time);
            return true;
        }

        private void Record(InputDefinition input, bool held)
        {
            var receipt = _controller.SubmitInput(new InputSignal(input,
                held ? InputPhase.Started : InputPhase.Canceled, held ? Vector2.right : Vector2.zero,
                held, Time.realtimeSinceStartupAsDouble));
            LogReceipt(receipt);
        }

        private void LogReceipt(ActionSubmission receipt) => Debug.Log(
            $"[Buffer] request={receipt.RequestId} accepted={receipt.Accepted} {receipt.Reason}", this);

        private void LogPosition() => Debug.Log(
            $"[Buffer] current={_controller.CurrentSession?.Action.DisplayName} time={_controller.CurrentTime:F2}", this);

        [ContextMenu("1 Buffer - Capture then execute High at natural exit")]
        public void ShowBuffer()
        {
            if (!Begin(_source)) return;
            Record(_gate, true); // 无路由匹配的 Gate 输入仍更新状态，accepted=false 是预期。
            Record(_attack, true);
            _controller.Tick(0.25f);
            LogPosition(); // 1.75s，仍为来源动作。
            _controller.Tick(0.5f);
            LogPosition(); // 退出后 High。
        }

        [ContextMenu("2 Buffer - Gate released then fallback to Low")]
        public void ShowFallback()
        {
            if (!Begin(_source)) return;
            Record(_gate, true);
            Record(_attack, true);
            Record(_gate, false);
            _controller.Tick(0.75f);
            LogPosition(); // 原始 Attack 仍为 Started，但 Gate 当前状态已失效，Low 胜出。
        }

        [ContextMenu("3 Same tag windows - Each request executes only once")]
        public void ShowOverlappingWindows()
        {
            if (!Begin(_overlapSource, 1.75f)) return;
            LogReceipt(_controller.SignalEvent(_signal)); // 被两个同 Tag 实例捕获。
            _controller.Tick(0.5f); // 第一个退出，事件 #1；来源继续播放。
            LogReceipt(_controller.SignalEvent(_signal)); // 第一个已退出，只有第二个捕获。
            _controller.Tick(0.5f); // 尚未退出第二个，不应出现事件 #2。
            LogPosition();
            _controller.Tick(0.5f); // 第二个退出，只出现第二个请求的事件 #2。
            LogPosition();
        }

        [ContextMenu("4 Interrupt - Discard captured request")]
        public void ShowInterrupt()
        {
            if (!Begin(_source)) return;
            Record(_attack, true);
            _controller.ForcePlay(_targetAction);
            _controller.Tick(1f);
            LogPosition(); // 缓冲结果 Canceled，不能再切去 Low。
        }

        [ContextMenu("5 Direct request - Buffer until natural exit")]
        public void ShowDirectRequest()
        {
            if (!Begin(_source)) return;
            LogReceipt(_controller.RequestAction(_targetAction));
            _controller.Tick(0.75f);
            LogPosition();
        }

        [ContextMenu("6 Outside window - No global preload")]
        public void ShowOutsideWindow()
        {
            if (!Begin(_source, 0.5f)) return;
            Record(_attack, true); // accepted=false。
            _controller.Tick(2f);
            LogPosition(); // 仍为来源动作，没有在后续窗口补捕获。
        }

        [ContextMenu("7 Stop - Cancel captured request")]
        public void ShowStop()
        {
            if (!Begin(_source)) return;
            Record(_attack, true);
            _controller.Stop();
            _controller.Tick(2f);
            LogPosition();
        }

        private void OnDisable()
        {
            _controller?.Dispose();
            _controller = null;
        }
    }
}
