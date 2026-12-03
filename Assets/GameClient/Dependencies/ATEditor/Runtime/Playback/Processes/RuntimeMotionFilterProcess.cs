namespace ATEditor
{
    [ProcessBinding(typeof(MotionFilterClip), PlayMode.Runtime)]
    public class RuntimeMotionFilterProcess : MotionWindowProcess<MotionFilterClip>
    {
        protected override void EnterLegacy(IMotionWindowHandler handler)
        {
            handler.EnableLocalDeltaFilter(clip.localDeltaFilterMode);
            handler.EnableCollisionMode(clip.collisionMode, clip.obstacleMask);
        }
        protected override void ExitLegacy(IMotionWindowHandler handler)
        {
            handler.DisableLocalDeltaFilter();
            handler.DisableCollisionMode();
        }
    }
}
