using ActionSystem.InputSystem;
using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    [RequireComponent(typeof(ActionDirector))]
    public sealed class MinimalRouteSample : MonoBehaviour
    {
        [SerializeField] private ActionConfigAsset _source;
        [SerializeField] private InputBindingAsset _bindings;

        private ActionController _controller;
        private ActionInputRuntime _inputRuntime;

        private void OnEnable()
        {
            if (_source == null || _bindings == null)
            {
                Debug.LogError("请指定来源动作与输入绑定集。", this);
                return;
            }
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()));
            _controller.Started += session => Debug.Log($"[Route] Started {session.Action.DisplayName} playback={session.PlaybackId}", this);
            _controller.Interrupted += session => Debug.Log($"[Route] Interrupted {session.Action.DisplayName}", this);
            _controller.Completed += session => Debug.Log($"[Route] Completed {session.Action.DisplayName}", this);
            _controller.Failed += session => Debug.LogException(session.Error, this);
            _controller.RequestExecuted += result => Debug.Log(
                $"[Route] request={result.Request.RequestId} result={result.Status} playback={result.Session?.PlaybackId} {result.Reason}", this);

            _inputRuntime = new ActionInputRuntime(_controller, _bindings)
            { SubmissionFilter = signal => signal.Phase == InputPhase.Started };
            _inputRuntime.Submitted += LogSubmission;
            Restart();
        }

        private void LogSubmission(InputSignal signal, ActionSubmission receipt) =>
            Debug.Log($"[Route] t={_controller.CurrentTime:F2} request={receipt.RequestId} accepted={receipt.Accepted} {receipt.Reason}", this);

        private void Update()
        {
            _controller?.SetPresentationTimeScale(Time.timeScale);
            _controller?.Tick(Time.deltaTime);
        }

        [ContextMenu("Restart A")]
        public void Restart()
        {
            _controller?.ForcePlay(_source);
        }

        private void OnDisable()
        {
            _inputRuntime?.Dispose();
            _inputRuntime = null;
            _controller?.Dispose();
            _controller = null;
        }
    }
}
