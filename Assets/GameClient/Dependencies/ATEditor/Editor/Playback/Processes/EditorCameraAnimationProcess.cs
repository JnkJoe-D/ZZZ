using ATEditor.Editor;

namespace ATEditor
{
    [ProcessBinding(typeof(CameraAnimationClip), PlayMode.EditorPreview)]
    public class EditorCameraAnimationProcess : ProcessBase<CameraAnimationClip>
    {
        public override void OnUpdate(float currentTime, float deltaTime)
        {
            if (currentTime >= clip.StartTime && currentTime < clip.EndTime)
                CameraAnimationPreviewWindow.Follow(clip, context.OwnerTransform, currentTime - clip.StartTime);
        }
    }
}
