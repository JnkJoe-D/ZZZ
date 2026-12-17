using System;
using UnityEngine;
using UnityEngine.Playables;

namespace ATEditor
{
    /// <summary>演出预制体提供只读的制作入口，片段不再持有第二份 Timeline 引用。</summary>
    public interface ICinematicSource
    {
        PlayableAsset Timeline { get; }
        string ValidationError { get; }
#if UNITY_EDITOR
        // 预览窗口拥有独立场景和相机。关闭时随场景一起释放实例。
        Action<float> CreatePreview(Transform actor, Transform stage, Camera camera);
#endif
    }

    [Serializable]
    [ClipDefinition(typeof(CameraTrack), "镜头演出")]
    public class CameraAnimationClip : ClipBase
    {
        [ActionProperty("演出预制体")]
        public GameObject cameraPrefab;

        [ActionAssetReference("cameraPrefab")]
        public ActionAssetReference cameraRef = new ActionAssetReference();

        public CameraAnimationClip()
        {
            clipName = "镜头演出";
            duration = 2.0f;
        }

        public override ClipBase Clone()
        {
            return new CameraAnimationClip
            {
                clipName = clipName,
                startTime = startTime,
                duration = duration,
                isEnabled = isEnabled,
                cameraPrefab = cameraPrefab,
                cameraRef = new ActionAssetReference(cameraRef.guid, cameraRef.assetName, cameraRef.assetPath)
            };
        }
    }
}
