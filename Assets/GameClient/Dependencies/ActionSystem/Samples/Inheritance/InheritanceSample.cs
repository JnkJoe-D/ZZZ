using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    [RequireComponent(typeof(ActionDirector))]
    public sealed class InheritanceSample : MonoBehaviour
    {
        [SerializeField] private ActionConfigAsset _before;
        [SerializeField] private ActionConfigAsset _none;
        [SerializeField] private ActionConfigAsset _inheritedFirst;
        [SerializeField] private ActionConfigAsset _selfFirst;
        [SerializeField] private ActionConfigAsset _overrideSelf;
        [SerializeField] private ActionConfigAsset _highPrioritySelf;
        [SerializeField] private ActionConfigAsset _requiresBefore;
        [SerializeField] private InputDefinition _attack;
        private ActionController _controller;

        private void OnEnable() => ResetController();

        private void ResetController()
        {
            _controller?.Dispose();
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()));
            _controller.Started += session => Debug.Log($"[Inheritance] Started {session.Action.DisplayName}" +
                $" previous={session.PreviousAction?.DisplayName}", this);
            _controller.Failed += session => Debug.LogException(session.Error, this);
            _controller.RequestExecuted += result => Debug.Log($"[Inheritance] request={result.Request.RequestId}" +
                $" status={result.Status} target={result.Candidate?.TargetAction?.DisplayName}" +
                $" order={result.Candidate?.RouteOrder} {result.Reason}", this);
        }

        private void Begin(ActionConfigAsset action, bool withPrevious = true)
        {
            // 各菜单独立演示；Stop 保留播放历史，重新装配 Controller 才得到无前置状态。
            ResetController();
            if (withPrevious) _controller.ForcePlay(_before);
            _controller.ForcePlay(action);
            _controller.Tick(1.5f);
        }

        private void SubmitAttack()
        {
            var receipt = _controller.SubmitInput(new InputSignal(_attack, InputPhase.Started,
                Vector2.right, true, Time.realtimeSinceStartupAsDouble));
            LogReceipt(receipt);
            _controller.Tick(0f);
        }

        private void LogReceipt(ActionSubmission receipt) => Debug.Log(
            $"[Inheritance] request={receipt.RequestId} accepted={receipt.Accepted} {receipt.Reason}", this);

        [ContextMenu("1 None - Self target")]
        public void ShowNone() { Begin(_none); SubmitAttack(); }

        [ContextMenu("2 Inherited first - Shared inherited target")]
        public void ShowInheritedFirst() { Begin(_inheritedFirst); SubmitAttack(); }

        [ContextMenu("3 Self first - Self target")]
        public void ShowSelfFirst() { Begin(_selfFirst); SubmitAttack(); }

        [ContextMenu("4 Override self - Inherited target")]
        public void ShowOverride() { Begin(_overrideSelf); SubmitAttack(); }

        [ContextMenu("5 Override without previous - Fallback to self")]
        public void ShowNoPrevious() { Begin(_overrideSelf, false); SubmitAttack(); }

        [ContextMenu("6 Higher priority beats inherit order - Self target")]
        public void ShowPriority() { Begin(_highPrioritySelf); SubmitAttack(); }

        [ContextMenu("7 Normal route then inherit - Inherited target")]
        public void ShowRouteEntry()
        {
            ResetController();
            _controller.ForcePlay(_before);
            _controller.Tick(1.5f);
            LogReceipt(_controller.RequestAction(_inheritedFirst));
            _controller.Tick(0f); // Before 的过渡表从 1.5 秒切入，Execute 窗口已打开。
            SubmitAttack();
        }

        [ContextMenu("8 Inherited route back to current action is excluded")]
        public void ShowSelfLoopFilter()
        {
            Begin(_inheritedFirst);
            LogReceipt(_controller.RequestAction(_inheritedFirst)); // accepted=false，不继承返回当前动作的路由。
            _controller.Tick(0f);
        }

        [ContextMenu("9 Previous action condition - Accept with Before")]
        public void ShowPreviousCondition() { Begin(_requiresBefore); SubmitAttack(); }

        [ContextMenu("10 Previous action condition - Reject without Before")]
        public void ShowMissingPrevious() { Begin(_requiresBefore, false); SubmitAttack(); }

        private void OnDisable()
        {
            _controller?.Dispose();
            _controller = null;
        }
    }
}
