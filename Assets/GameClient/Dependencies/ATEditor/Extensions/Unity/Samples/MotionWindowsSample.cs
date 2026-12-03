using UnityEngine;

namespace ATEditor
{
    /// <summary>
    /// 独立样例：在隔离场景的模型父对象上添加本组件，绑定一段带根运动的动画。
    /// 仅通过 Director 正常播放现有片段，不手工创建 Handler 或提交模拟根运动。
    /// </summary>
    [RequireComponent(typeof(ActionDirector), typeof(ActionMotionBinding))]
    public sealed class MotionWindowsSample : MonoBehaviour
    {
        [SerializeField] private UnityEngine.AnimationClip _animation;
        private ActionTimeline _timeline;
        private ActionDirector _director;
        private Vector3 _startPosition;
        private Quaternion _startRotation;

        private void Start()
        {
            _director = GetComponent<ActionDirector>();
            _startPosition = transform.position;
            _startRotation = transform.rotation;
            if (_animation == null)
            {
                Debug.LogWarning("[MotionWindowsSample] 请绑定带根运动的动画，并在 ActionMotionBinding 中确认视觉节点。", this);
                return;
            }
            _timeline = ScriptableObject.CreateInstance<ActionTimeline>();
            _timeline.name = "MotionWindowsSample_Runtime";
            float duration = Mathf.Max(1f, _animation.length);
            var group = _timeline.AddGroup("默认运动与视觉补偿");
            var animation = new AnimationTrack { isMasterTrack = true };
            animation.clips.Add(new AnimationClip { animationClip = _animation, Duration = duration, BlendInDuration = 0f });
            group.tracks.Add(animation);
            var motion = new MotionWindowTrack();
            motion.clips.Add(new MotionFilterClip { Duration = duration * 0.4f,
                localDeltaFilterMode = MotionWindowLocalDeltaFilterMode.ZeroLocalXZ });
            motion.clips.Add(new VisualOffsetClip { Duration = duration * 0.4f,
                visualOffsetMode = MotionWindowVisualOffsetMode.XZ });
            motion.clips.Add(new VisualOffsetRecoverClip { StartTime = duration * 0.4f, Duration = duration * 0.3f });
            motion.clips.Add(new VisualRotationOffsetClip { StartTime = duration * 0.7f, Duration = duration * 0.3f,
                snapRootOnEnter = false, initialCounterYaw = -90f });
            group.tracks.Add(motion);
            _timeline.RecalculateDuration();
            _director.UpdateAutomatically = true;
            _director.Play(_timeline);
        }
        private void OnGUI()
        {
            if (_director == null || _timeline == null) return;
            GUI.Label(new Rect(16, 16, 700, 30), "前40%物理位移过滤＋模型偏移，随后30%回正，最后30%视觉旋转补偿。");
            if (GUI.Button(new Rect(16, 50, 110, 30), "重播"))
            {
                _director.Stop();
                transform.SetPositionAndRotation(_startPosition, _startRotation);
                _director.Play(_timeline);
            }
            if (GUI.Button(new Rect(136, 50, 110, 30), _director.IsPaused ? "恢复" : "暂停"))
            {
                if (_director.IsPaused) _director.Resume(); else _director.Pause();
            }
            if (GUI.Button(new Rect(256, 50, 110, 30), "停止")) _director.Stop();
        }
        private void OnDisable() { if (_director != null) _director.Stop(); }
        private void OnDestroy()
        {
            if (_director != null) _director.Stop();
            if (_timeline != null) Destroy(_timeline);
        }
    }
}
