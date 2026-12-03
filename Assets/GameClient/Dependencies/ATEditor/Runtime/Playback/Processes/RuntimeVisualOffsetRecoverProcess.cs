namespace ATEditor
{
    [ProcessBinding(typeof(VisualOffsetRecoverClip), PlayMode.Runtime)]
    public class RuntimeVisualOffsetRecoverProcess : MotionWindowProcess<VisualOffsetRecoverClip>
    {
        protected override void EnterLegacy(IMotionWindowHandler handler)
        {
            handler.EnableVisualOffsetRecover(clip.recoverySpeed);
        }
        protected override void ExitLegacy(IMotionWindowHandler handler)
        {
            handler.DisableVisualOffsetRecover();
        }
    }
}
