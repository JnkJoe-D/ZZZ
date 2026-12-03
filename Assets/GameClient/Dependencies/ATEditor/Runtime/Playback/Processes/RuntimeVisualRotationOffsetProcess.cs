namespace ATEditor
{
    [ProcessBinding(typeof(VisualRotationOffsetClip), PlayMode.Runtime)]
    public class RuntimeVisualRotationOffsetProcess : MotionWindowProcess<VisualRotationOffsetClip>
    {
        protected override void EnterLegacy(IMotionWindowHandler handler)
        {
            handler.EnableVisualRotationOffset(clip);
        }
        protected override void ExitLegacy(IMotionWindowHandler handler)
        {
            handler.DisableVisualRotationOffset();
        }
        protected override void UpdateLegacy(IMotionWindowHandler handler, float normalizedTime) =>
            handler.UpdateVisualRotationOffset(normalizedTime);
    }
}
