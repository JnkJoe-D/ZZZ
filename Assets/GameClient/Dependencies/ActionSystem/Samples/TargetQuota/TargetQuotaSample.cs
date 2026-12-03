using System;
using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    [Serializable, SubclassDisplayName("示例配额提交计数")]
    public sealed class SampleQuotaCommitOperation : IRouteCommitOperation
    {
        public bool CanCommit(in RouteEvaluationContext context, ActionConfigAsset targetAction) =>
            context.Services?.GetService(typeof(TargetQuotaSample)) is TargetQuotaSample;
        public void Commit(RouteExecutionContext context) =>
            ((TargetQuotaSample)context.Services.GetService(typeof(TargetQuotaSample))).RecordCommit();
    }

    /// <summary>保留原有目标顺序与次数配置，菜单显式驱动；不是自动测试。</summary>
    [RequireComponent(typeof(ActionDirector))]
    public sealed class TargetQuotaSample : MonoBehaviour, IServiceProvider, IActionEventReceiver
    {
        private enum Behavior { Normal, ReplaceBeforeAction, ReplaceAfterAction, ThrowOnB }
        [SerializeField] private ActionConfigAsset _eventSource;
        [SerializeField] private ActionConfigAsset _finiteSource;
        [SerializeField] private ActionConfigAsset _orderedSource;
        [SerializeField] private ActionConfigAsset _replacement;
        [SerializeField] private InputDefinition _input;
        [SerializeField] private EventDefinition _eventA;
        [SerializeField] private EventDefinition _eventB;
        [SerializeField] private EventDefinition _eventC;
        private ActionController _controller;
        private Behavior _behavior;
        private bool _rejectA;
        private int _commitCount;

        public object GetService(Type type) => type == typeof(IActionEventReceiver) ||
            type == typeof(TargetQuotaSample) ? this : null;
        public bool CanReceive(EventDefinition definition) =>
            definition == _eventA ? !_rejectA : definition == _eventB || definition == _eventC;
        public void RecordCommit() => _commitCount++;

        public void Receive(EventDefinition definition, RouteExecutionContext context)
        {
            if (definition == _eventB && _behavior == Behavior.ThrowOnB)
                throw new InvalidOperationException("示例事件 B 执行失败。");
            Debug.Log($"[TargetQuota] Event {definition.SemanticName}" +
                $" source={context.SourceSession.Action.DisplayName} targetState={context.TargetSession?.State}", this);
            if (definition == _eventA && _behavior == Behavior.ReplaceBeforeAction ||
                definition == _eventC && _behavior == Behavior.ReplaceAfterAction)
                _controller.ForcePlay(_replacement);
        }

        private void OnEnable() => Reset();

        private void Reset()
        {
            _controller?.Dispose();
            _behavior = Behavior.Normal;
            _rejectA = false;
            _commitCount = 0;
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()), this);
            _controller.RequestExecuted += result => Debug.Log($"[TargetQuota] request={result.Request.RequestId}" +
                $" status={result.Status} commits={_commitCount} current={_controller.CurrentSession?.Action.DisplayName}", this);
            _controller.Failed += session => Debug.Log($"[TargetQuota] Failed {session.Error?.Message}", this);
        }

        private ActionSession Begin(ActionConfigAsset source)
        {
            Reset();
            var session = _controller.ForcePlay(source);
            _controller.Tick(1.5f);
            return session;
        }

        private void Submit()
        {
            var receipt = _controller.SubmitInput(new InputSignal(_input, InputPhase.Started,
                Vector2.right, true, Time.realtimeSinceStartupAsDouble));
            Debug.Log($"[TargetQuota] accepted={receipt.Accepted} {receipt.Reason}", this);
            _controller.Tick(0f);
        }

        private void LogCounts(ActionSession source)
        {
            var route = source.Action.Routes[0];
            foreach (var target in route.Targets)
                if (target != null && target.IsValid()) Debug.Log($"[TargetQuota] {target.DisplayName}" +
                    $" count={source.GetExecutedCount(route, target)}", this);
        }

        [ContextMenu("1 Partial quota - A once, B unlimited, C twice")]
        public void ShowPartialQuota()
        {
            var source = Begin(_eventSource);
            Submit(); Submit(); Submit();
            LogCounts(source); // A=1、B=3、C=2。
        }

        [ContextMenu("2 Exhausted A receiver unavailable - B and C still execute")]
        public void ShowExhaustedCapability()
        {
            var source = Begin(_eventSource);
            Submit();
            _rejectA = true;
            Submit();
            LogCounts(source); // A=1、B=2、C=2，不再校验已耗尽的 A。
        }

        [ContextMenu("3 All consumed - Reject without another commit")]
        public void ShowAllConsumed()
        {
            var source = Begin(_finiteSource);
            Submit(); Submit();
            LogCounts(source); // 第二次拒绝，提交计数仍为 1。
        }

        [ContextMenu("4 Ordered A - Action - C, counts belong to source")]
        public void ShowOrderedTargets()
        {
            var source = Begin(_orderedSource);
            Submit();
            LogCounts(source); // A/动作/C 各一次，保存在旧 source 会话。
        }

        [ContextMenu("5 Before action callback replaces playback - Stop chain")]
        public void ShowReplaceBeforeAction()
        {
            var source = Begin(_orderedSource);
            _behavior = Behavior.ReplaceBeforeAction;
            Submit(); LogCounts(source); // A=1、动作=0、C=0，Replacement 保持播放。
        }

        [ContextMenu("6 Last event callback replaces playback - Canceled result")]
        public void ShowReplaceAfterAction()
        {
            var source = Begin(_orderedSource);
            _behavior = Behavior.ReplaceAfterAction;
            Submit(); LogCounts(source); // 都已成功记数，但旧执行链被替换，结果 Canceled。
        }

        [ContextMenu("7 Event B throws - Keep A count, B not consumed")]
        public void ShowFailure()
        {
            var source = Begin(_eventSource);
            _behavior = Behavior.ThrowOnB;
            try { Submit(); }
            catch (InvalidOperationException error) { Debug.Log($"[TargetQuota] Expected: {error.Message}", this); }
            LogCounts(source); // A=1、B=0、C=0。
            _behavior = Behavior.Normal;
            Submit(); // 显式新请求，不是自动重试；仅执行 B/C。
            LogCounts(source);
        }

        [ContextMenu("8 Replay - New session gets fresh quota")]
        public void ShowReplay()
        {
            var old = Begin(_finiteSource);
            Submit();
            var next = _controller.ForcePlay(_finiteSource);
            _controller.Tick(1.5f);
            Submit();
            LogCounts(old); LogCounts(next); // 两个会话独立，各 A=1、C=1。
        }

        private void OnDisable()
        {
            _controller?.Dispose();
            _controller = null;
        }
    }
}
