namespace ATEditor
{
    [ProcessBinding(typeof(RotationFilterClip), PlayMode.Runtime)]
    public class RuntimeRotationFilterProcess : MotionWindowProcess<RotationFilterClip>
    {
        protected override void EnterLegacy(IMotionWindowHandler handler)
        {
            handler.EnableRotationFilter(clip);
        }
        protected override void ExitLegacy(IMotionWindowHandler handler)
        {
            handler.DisableRotationFilter();
        }
    }
}
