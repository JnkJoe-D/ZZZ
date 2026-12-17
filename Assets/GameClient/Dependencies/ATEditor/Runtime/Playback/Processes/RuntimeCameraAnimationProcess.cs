namespace ATEditor
{
    [ProcessBinding(typeof(CameraAnimationClip), PlayMode.Runtime)]
    public class RuntimeCameraAnimationProcess : ProcessBase<CameraAnimationClip>
    {
        private ICameraHandler _handler;

        public override void OnEnable() => _handler = context.GetService<ICameraHandler>();

        public override void OnUpdate(float currentTime, float deltaTime)
        {
            // Runner 在进入、跳转、正常推进时都会采样，退出前还会补一次边界值。
            if (clip.cameraPrefab != null && currentTime >= clip.StartTime && currentTime < clip.EndTime)
                _handler?.SampleCinematic(clip, currentTime - clip.StartTime);
        }

        public override void OnExit() => _handler?.StopCinematic(clip);
        public override void OnStop() => _handler?.StopCinematic(clip);

        public override void Reset()
        {
            _handler = null;
            base.Reset();
        }
    }
}
