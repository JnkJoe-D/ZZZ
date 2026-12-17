using System;
using UnityEngine;

namespace ATEditor
{
    [Serializable]
    public class StrikeSettings
    {
        [ActionProperty("命中效果 ID")]
        public int hitEffectId = 0;

        // ── 打击反馈 ──
        [ActionProperty("启用顿帧")]
        public bool enableHitStop = false;

        [ActionProperty("顿帧时长(秒)")]
        [ATShowIf("enableHitStop", true)]
        public float hitStopDuration = 0.05f;

        [ActionProperty("顿帧倍率")]
        [ATShowIf("enableHitStop", true)]
        public float hitStopScale = 0f;

        [ActionProperty("受击硬直时长(秒)")]
        public float hitStunDuration = 0.3f;

        // ── 受击特效 ──
        [ActionProperty("受击特效")]
        public GameObject hitVFXPrefab;

        [ActionAssetReference("hitVFXPrefab")][HideInInspector]
        public ActionAssetReference hitVFXRef = new ActionAssetReference();

        [ActionProperty("受击特效高度")]
        public float hitVFXHeight = 1.0f;

        [ActionProperty("受击特效预览偏移")]
        public Vector2 hitVFXPreviewOffsetXZ = Vector2.zero;

        [ActionProperty("受击特效缩放")]
        public Vector3 hitVFXScale = Vector3.one;

        [ActionProperty("受击特效是否跟随目标")]
        public bool followTarget = true;

        // ── 受击音效 ──
        [ActionProperty("受击音效")]
        public UnityEngine.AudioClip hitAudioClip;

        [ActionAssetReference("hitAudioClip")][HideInInspector]
        public ActionAssetReference hitAudioRef = new ActionAssetReference();

        public void CopyFrom(StrikeSettings source, StrikeGroup groups = StrikeGroup.All)
        {
            if ((groups & StrikeGroup.Effect) != 0) hitEffectId = source.hitEffectId;
            if ((groups & StrikeGroup.Stop) != 0)
            {
                enableHitStop = source.enableHitStop;
                hitStopDuration = source.hitStopDuration;
                hitStopScale = source.hitStopScale;
            }
            if ((groups & StrikeGroup.Stun) != 0) hitStunDuration = source.hitStunDuration;
            if ((groups & StrikeGroup.Visual) != 0)
            {
                hitVFXPrefab = source.hitVFXPrefab;
                hitVFXRef = CopyReference(source.hitVFXRef);
                hitVFXHeight = source.hitVFXHeight;
                hitVFXPreviewOffsetXZ = source.hitVFXPreviewOffsetXZ;
                hitVFXScale = source.hitVFXScale;
                followTarget = source.followTarget;
            }
            if ((groups & StrikeGroup.Audio) != 0)
            {
                hitAudioClip = source.hitAudioClip;
                hitAudioRef = CopyReference(source.hitAudioRef);
            }
        }

        private static ActionAssetReference CopyReference(ActionAssetReference value) =>
            value == null ? new ActionAssetReference() : new ActionAssetReference(value.guid, value.assetName, value.assetPath);
    }

    // 旧时间轴和生成物的兼容字段。新打击片段从 HitSequence 读取。
    [Serializable]
    public class DetectConfig : StrikeSettings
    {
        // ── 打击模式 ──
        [ActionProperty("打击模式")]
        public HitMode hitMode = HitMode.Once;

        [ActionProperty("多段次数")]
        [ATShowIf("hitMode", HitMode.Times)]
        public int multiHitCount = 3;

        [ActionProperty("多段总时长")]
        [ATShowIf("hitMode", HitMode.Times)]
        public float multiHitDuration = 0.2f;

        [HideInInspector] public int lastHitEffectId;
        public int EffectiveHitCount => hitMode == HitMode.Times && multiHitDuration > 0f && multiHitCount > 1
            ? multiHitCount : 1;

        public DetectConfig Clone()
        {
            var copy = (DetectConfig)MemberwiseClone();
            copy.CopyFrom(this);
            return copy;
        }
    }
}
