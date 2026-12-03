using System;
using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    /// <summary>显式 Tick 的生命周期示例，不自动运行场景或断言结果。</summary>
    [RequireComponent(typeof(ActionDirector))]
    public sealed class LifecycleSample : MonoBehaviour, IServiceProvider, IActionEventReceiver
    {
        [SerializeField] private ActionConfigAsset _defaultSource;
        [SerializeField] private ActionConfigAsset _staySource;
        [SerializeField] private ActionConfigAsset _followSource;
        [SerializeField] private ActionConfigAsset _bufferSource;
        [SerializeField] private ActionConfigAsset _autoSource;
        [SerializeField] private ActionConfigAsset _eventSource;
        [SerializeField] private ActionConfigAsset _earlySource;
        [SerializeField] private ActionConfigAsset _zeroSelf;
        [SerializeField] private ActionConfigAsset _missingFollowSource;
        [SerializeField] private ActionConfigAsset _root;
        [SerializeField] private ActionConfigAsset _replacement;
        [SerializeField] private InputDefinition _input;
        [SerializeField] private EventDefinition _event;
        private ActionController _controller;

        public object GetService(Type type) => type == typeof(IActionEventReceiver) ? this : null;
        public bool CanReceive(EventDefinition definition) => definition == _event;
        public void Receive(EventDefinition definition, RouteExecutionContext context) =>
            Debug.Log($"[Lifecycle] Exit event source={context.SourceSession.State}", this);

        private void OnEnable() => Reset();

        private void Reset()
        {
            _controller?.Dispose();
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()), this)
            { DefaultAction = _root };
            _controller.Started += session => Debug.Log($"[Lifecycle] Started {session.Action.DisplayName}", this);
            _controller.Completed += session => Debug.Log($"[Lifecycle] Completed {session.Action.DisplayName}", this);
            _controller.Interrupted += session => Debug.Log($"[Lifecycle] Interrupted {session.Action.DisplayName}", this);
            _controller.Failed += session => Debug.Log($"[Lifecycle] Failed {session.Action.DisplayName}: {session.Error?.Message}", this);
            _controller.RequestExecuted += result => Debug.Log($"[Lifecycle] request={result.Request.RequestId}" +
                $" status={result.Status} target={result.Session?.Action.DisplayName} {result.Reason}", this);
        }

        private void Begin(ActionConfigAsset action)
        {
            Reset();
            _controller.ForcePlay(action);
        }

        private void LogPosition() => Debug.Log($"[Lifecycle] current={_controller.CurrentSession?.Action.DisplayName}" +
            $" time={_controller.CurrentTime:F2} playing={_controller.IsPlaying}", this);

        private void Capture()
        {
            _controller.Tick(1.5f);
            var receipt = _controller.SubmitInput(new InputSignal(_input, InputPhase.Started,
                Vector2.right, true, Time.realtimeSinceStartupAsDouble));
            Debug.Log($"[Lifecycle] captured={receipt.Accepted} request={receipt.RequestId}", this);
        }

        [ContextMenu("1 Default - Finish then root")]
        public void ShowDefault() { Begin(_defaultSource); _controller.Tick(2.5f); LogPosition(); }

        [ContextMenu("2 Stay - Finish without root")]
        public void ShowStay() { Begin(_staySource); _controller.Tick(2.5f); LogPosition(); }

        [ContextMenu("3 Follow - Use source transition start time")]
        public void ShowFollow() { Begin(_followSource); _controller.Tick(2.5f); LogPosition(); }

        [ContextMenu("4 Buffer at completion - Pause, resume, beat Auto and follow")]
        public void ShowBuffer()
        {
            Begin(_bufferSource); Capture();
            _controller.Pause();
            _controller.Tick(1f); LogPosition(); // 暂停仍为 1.5 秒，不能释放缓冲。
            _controller.Resume();
            _controller.Tick(0.75f); LogPosition(); // Buffer 优先级 10，高于 Auto 0；不播放配置后续。
        }

        [ContextMenu("5 Auto exit at completion - Beat follow")]
        public void ShowAuto() { Begin(_autoSource); _controller.Tick(2.5f); LogPosition(); }

        [ContextMenu("6 Exit events only - No fallback")]
        public void ShowExitEvent() { Begin(_eventSource); _controller.Tick(2.5f); LogPosition(); }

        [ContextMenu("7 Early exit - Source speed 2, exit 1, target start 0.25")]
        public void ShowEarly()
        {
            Reset();
            _controller.ForcePlay(_earlySource, time: new TimelineTimeParameters(0f, 2f));
            _controller.Tick(0.5f); LogPosition(); // 逻辑半秒到源动作 1 秒，后续从 0.25 秒开始。
        }

        [ContextMenu("8 Completed callback ForcePlay - Keep replacement")]
        public void ShowCompletionOverride()
        {
            Begin(_followSource);
            _controller.Completed += source => { if (source.Action == _followSource) _controller.ForcePlay(_replacement); };
            _controller.Tick(2.5f); LogPosition();
        }

        [ContextMenu("9 Stop buffered source and suppress completion fallback")]
        public void ShowStop()
        {
            Begin(_bufferSource); Capture();
            _controller.Stop();
            _controller.Tick(1f); LogPosition(); // 仅打断，不触发自然完成/后续。
            Begin(_followSource);
            _controller.Completed += source => { if (source.Action == _followSource) _controller.Stop(); };
            _controller.Tick(2.5f); LogPosition(); // 回调 Stop 也不能被旧完成策略覆盖。
        }

        [ContextMenu("10 Zero-duration self follow - Bounded per tick")]
        public void ShowZeroSelf()
        {
            Begin(_zeroSelf);
            _controller.Tick(0.1f); LogPosition();
            _controller.Tick(0.1f); LogPosition(); // 每次只处理当前完成批次，不递归排空整条链。
        }

        [ContextMenu("11 Missing follow timeline - Report failed, no silent root")]
        public void ShowMissingFollow() { Begin(_missingFollowSource); _controller.Tick(2.5f); LogPosition(); }

        private void OnDisable()
        {
            _controller?.Dispose();
            _controller = null;
        }
    }
}
