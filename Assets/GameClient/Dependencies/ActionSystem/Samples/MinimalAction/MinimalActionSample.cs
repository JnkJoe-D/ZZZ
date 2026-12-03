using ATEditor;
using UnityEngine;

namespace ActionSystem.Samples
{
    /// <summary>单动作接线示例；不接入项目输入、路由、角色实体或配表。</summary>
    [RequireComponent(typeof(ActionDirector))]
    public sealed class MinimalActionSample : MonoBehaviour
    {
        [SerializeField] private ActionConfigAsset _action;
        [SerializeField] private bool _playOnEnable = true;
        [SerializeField, Min(0f)] private float _startTime;
        [SerializeField, Min(0f)] private float _speed = 0.25f;
        [SerializeField, Min(0f)] private float _crossfadeDuration = 0.1f;

        private ActionController _controller;

        private void OnEnable()
        {
            _controller = new ActionController(new ATEditorPlaybackAdapter(GetComponent<ActionDirector>()));
            _controller.Started += session => Log("Started", session);
            _controller.Completed += session => Log("Completed", session);
            _controller.Interrupted += session => Log("Interrupted", session);
            _controller.Failed += session => Debug.LogException(session.Error, this);
            if (_playOnEnable) PlayAction();
        }

        private void Update()
        {
            _controller?.SetPresentationTimeScale(Time.timeScale);
            _controller?.Tick(Time.deltaTime);
        }

        private void OnDisable()
        {
            _controller?.Dispose();
            _controller = null;
        }

        [ContextMenu("Play Action")]
        public void PlayAction()
        {
            if (_controller == null) return;
            _controller.SetPresentationTimeScale(Time.timeScale);
            var session = _controller.ForcePlay(_action,
                new TimelineTransitionParameters(_crossfadeDuration),
                new TimelineTimeParameters(_startTime, _speed));
            if (session == null || session.State == ActionSessionState.Rejected)
                Debug.LogWarning("示例动作未被接受，请检查动作和时间轴引用及 Director 状态。", this);
        }

        [ContextMenu("Pause Action")]
        public void PauseAction() => _controller?.Pause();

        [ContextMenu("Resume Action")]
        public void ResumeAction() => _controller?.Resume();

        [ContextMenu("Stop Action")]
        public void StopAction() => _controller?.Stop();

        private void Log(string phase, ActionSession session)
        {
            Debug.Log($"[ActionSystem Sample] {phase}: {session.Action.DisplayName}, PlaybackId={session.PlaybackId}", this);
        }
    }
}
