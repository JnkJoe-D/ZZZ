namespace ATEditor
{
    [ProcessBinding(typeof(VisualOffsetClip), PlayMode.Runtime)]
    public class RuntimeVisualOffsetProcess : MotionWindowProcess<VisualOffsetClip>
    {
        protected override void EnterLegacy(IMotionWindowHandler handler)
        {
            handler.EnableVisualOffset(clip.visualOffsetMode);
        }
        protected override void ExitLegacy(IMotionWindowHandler handler)
        {
            handler.DisableVisualOffset();
        }
    }
}
