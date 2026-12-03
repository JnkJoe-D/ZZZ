using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    /// <summary>菜单提交确定的输入序列，直观看裁决规则；不是自动运行的测试。</summary>
    [RequireComponent(typeof(ActionDirector))]
    public sealed class ArbitrationSample : MonoBehaviour
    {
        [SerializeField] private ActionConfigAsset _prioritySource;
        [SerializeField] private ActionConfigAsset _tieSource;
        [SerializeField] private ActionConfigAsset _immediateSource;
        [SerializeField] private InputDefinition _firstInput;
        [SerializeField] private InputDefinition _secondInput;

        private ActionController _controller;

        private void OnEnable()
        {
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()));
            _controller.Started += session => Debug.Log($"[Arbitration] Started {session.Action.DisplayName}", this);
            _controller.Failed += session => Debug.LogException(session.Error, this);
            _controller.RequestExecuted += result => Debug.Log(
                $"[Arbitration] request={result.Request.RequestId} status={result.Status}" +
                $" target={result.Candidate?.TargetAction.DisplayName} priority={result.Candidate?.Priority}" +
                $" order={result.Candidate?.RouteOrder} {result.Reason}", this);
        }

        private void Update()
        {
            _controller?.SetPresentationTimeScale(Time.timeScale);
            _controller?.Tick(Time.deltaTime);
        }

        private void Begin(ActionConfigAsset source)
        {
            _controller.ForcePlay(source);
            _controller.Tick(1.5f); // 显式推进到共用示例时间轴的 Execute 窗口内。
        }

        private void Submit(InputDefinition definition)
        {
            var receipt = _controller.SubmitInput(new InputSignal(definition, InputPhase.Started,
                Vector2.right, true, Time.realtimeSinceStartupAsDouble));
            Debug.Log($"[Arbitration] request={receipt.RequestId} accepted={receipt.Accepted}" +
                $" current={_controller.CurrentSession?.Action.DisplayName} {receipt.Reason}", this);
        }

        [ContextMenu("1 Priority - Deferred C wins")]
        public void ShowPriority()
        {
            if (_controller == null) return;
            Begin(_prioritySource);
            Submit(_firstInput);
        }

        [ContextMenu("2 Same input tie - First route B wins")]
        public void ShowRouteOrder()
        {
            if (_controller == null) return;
            Begin(_tieSource);
            Submit(_firstInput);
        }

        [ContextMenu("3 Two inputs tie - Latest input C wins")]
        public void ShowInputOrder()
        {
            if (_controller == null) return;
            Begin(_tieSource);
            Submit(_firstInput);
            Submit(_secondInput);
        }

        [ContextMenu("4 Immediate triggers pool - Higher priority deferred B wins")]
        public void ShowImmediate()
        {
            if (_controller == null) return;
            Begin(_immediateSource);
            Submit(_firstInput);
            Submit(_secondInput);
        }

        private void OnDisable()
        {
            _controller?.Dispose();
            _controller = null;
        }
    }
}
