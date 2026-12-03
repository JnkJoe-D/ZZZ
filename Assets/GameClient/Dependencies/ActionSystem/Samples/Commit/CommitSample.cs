using System;
using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    // 隔离示例服务；余额与一次性标记属于实例，不写入动作资产。
    public sealed class CommitSampleState
    {
        public int Energy = 100;
        public bool FlagReady = true;
        public int CostCount;
        public int FlagCount;
        public bool ThrowOnFlagCommit;

        public void Pay(int amount)
        {
            if (amount < 0 || Energy < amount) throw new InvalidOperationException("示例费用不足。");
            Energy -= amount;
            CostCount++;
        }

        public void ConsumeFlag()
        {
            if (!FlagReady || ThrowOnFlagCommit) throw new InvalidOperationException("示例标记提交失败。");
            FlagReady = false;
            FlagCount++;
        }
    }

    [Serializable, SubclassDisplayName("示例费用操作"), SelectionCategory("示例")]
    public sealed class SampleCostOperation : IRouteCommitOperation
    {
        public int Amount = 30;
        public bool CanCommit(in RouteEvaluationContext context, ActionConfigAsset targetAction) =>
            context.Services?.GetService(typeof(CommitSampleState)) is CommitSampleState state &&
            Amount >= 0 && state.Energy >= Amount;
        public void Commit(RouteExecutionContext context) =>
            ((CommitSampleState)context.Services.GetService(typeof(CommitSampleState))).Pay(Amount);
    }

    [Serializable, SubclassDisplayName("示例一次性标记操作"), SelectionCategory("示例")]
    public sealed class SampleFlagOperation : IRouteCommitOperation
    {
        public bool CanCommit(in RouteEvaluationContext context, ActionConfigAsset targetAction) =>
            context.Services?.GetService(typeof(CommitSampleState)) is CommitSampleState state && state.FlagReady;
        public void Commit(RouteExecutionContext context) =>
            ((CommitSampleState)context.Services.GetService(typeof(CommitSampleState))).ConsumeFlag();
    }

    /// <summary>菜单显式驱动费用/标记流程；示例操作不会出现在正式类型选择菜单中。</summary>
    [RequireComponent(typeof(ActionDirector))]
    public sealed class CommitSample : MonoBehaviour, IServiceProvider, IActionEventReceiver
    {
        [SerializeField] private ActionConfigAsset _source;
        [SerializeField] private ActionConfigAsset _competition;
        [SerializeField] private ActionConfigAsset _eventOnly;
        [SerializeField] private InputDefinition _attack;
        [SerializeField] private EventDefinition _signal;
        private ActionController _controller;
        private CommitSampleState _state;

        public object GetService(Type type) => type == typeof(CommitSampleState) ? _state :
            type == typeof(IActionEventReceiver) ? this : null;
        public bool CanReceive(EventDefinition definition) => definition == _signal;
        public void Receive(EventDefinition definition, RouteExecutionContext context) =>
            Debug.Log($"[Commit] Event after operations: energy={_state.Energy} flag={_state.FlagReady}", this);

        private void OnEnable() => Reset();

        private void Reset(int energy = 100, bool flag = true)
        {
            _controller?.Dispose();
            _state = new CommitSampleState { Energy = energy, FlagReady = flag };
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()), this);
            _controller.RequestExecuted += result => Debug.Log($"[Commit] request={result.Request.RequestId}" +
                $" status={result.Status} target={result.Candidate?.TargetAction?.DisplayName} {result.Reason}", this);
            _controller.Failed += session => Debug.Log($"[Commit] Failed: {session.Error?.Message}", this);
        }

        private void Begin(ActionConfigAsset source, int energy = 100, bool flag = true)
        {
            Reset(energy, flag);
            _controller.ForcePlay(source);
            _controller.Tick(1.5f);
        }

        private void Submit()
        {
            var receipt = _controller.SubmitInput(new InputSignal(_attack, InputPhase.Started,
                Vector2.right, true, Time.realtimeSinceStartupAsDouble));
            Debug.Log($"[Commit] request={receipt.RequestId} accepted={receipt.Accepted} {receipt.Reason}", this);
        }

        private void Finish()
        {
            _controller.Tick(0f);
            LogState();
        }

        private void LogState() => Debug.Log($"[Commit] energy={_state.Energy} flag={_state.FlagReady}" +
            $" costCount={_state.CostCount} flagCount={_state.FlagCount}" +
            $" current={_controller.CurrentSession?.Action.DisplayName}", this);

        [ContextMenu("1 Winner - Pay once then consume flag then play")]
        public void ShowSuccess() { Begin(_source); Submit(); Finish(); }

        [ContextMenu("2 Insufficient energy - Reject without mutation")]
        public void ShowInsufficient() { Begin(_source, 10); Submit(); Finish(); }

        [ContextMenu("3 Missing flag - Do not pay")]
        public void ShowMissingFlag() { Begin(_source, flag: false); Submit(); Finish(); }

        [ContextMenu("4 Competing routes - Only winner pays 30")]
        public void ShowCompetition() { Begin(_competition); Submit(); Finish(); }

        [ContextMenu("5 Energy changed before resolution - Keep source")]
        public void ShowDynamicRecheck()
        {
            Begin(_source); Submit();
            _state.Energy = 0;
            Finish();
        }

        [ContextMenu("6 Prepare callback changes energy - No commit or resume")]
        public void ShowPrepareRecheck()
        {
            Begin(_source);
            _controller.Interrupted += session => { if (session.Action == _source) _state.Energy = 0; };
            Submit(); Finish();
        }

        [ContextMenu("7 Flag commit throws after payment - No refund")]
        public void ShowFailureAfterPayment()
        {
            Begin(_source);
            _state.ThrowOnFlagCommit = true;
            Submit();
            try { Finish(); }
            catch (InvalidOperationException error)
            {
                Debug.Log($"[Commit] Expected sample exception: {error.Message}", this);
                LogState();
            }
        }

        [ContextMenu("8 Events only - Commit then emit and keep source")]
        public void ShowEventsOnly() { Begin(_eventOnly); Submit(); Finish(); }

        private void OnDisable()
        {
            _controller?.Dispose();
            _controller = null;
        }
    }
}
