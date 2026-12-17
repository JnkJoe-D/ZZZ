using UnityEngine;

namespace ATEditor
{
    [ProcessBinding(typeof(OutlineClip), PlayMode.Runtime)]
    [ProcessBinding(typeof(OutlineClip), PlayMode.EditorPreview)]
    public sealed class OutlineProcess : ProcessBase<OutlineClip>
    {
        private CharacterOutlineController.Handle _owned;
        public override void OnEnter()
        {
            Release();
            bool timed = clip.independent && context.PlayMode == PlayMode.Runtime;
            float age = Mathf.Max(0, context.CurrentTime - clip.StartTime);
            if (timed && age >= clip.seconds) return;
            var handle = CharacterOutlineController.Play(context.Owner, clip.profile, timed ? clip.seconds : -1);
            if (handle == null) return;
            if (clip.overrideColor) handle.Color = clip.color;
            if (clip.overrideWidth) handle.Width = clip.width;
            if (clip.overrideIntensity) handle.Intensity = clip.intensity;
            if (clip.overridePriority) handle.Priority = clip.priority;
            if (timed) handle.Age = age;
            else { _owned = handle; OnSeek(context.CurrentTime); }
        }

        public override void OnUpdate(float currentTime, float deltaTime) => OnSeek(currentTime);
        public override void OnSeek(float targetTime) =>
            _owned?.Sample(targetTime - clip.StartTime, clip.independent ? clip.seconds : clip.Duration);
        private void Release() { _owned?.Dispose(); _owned = null; }
        public override void OnExit() => Release();
        public override void OnStop() => Release();
        public override void OnDisable() => Release();
        public override void Reset() { Release(); base.Reset(); }
    }
}
