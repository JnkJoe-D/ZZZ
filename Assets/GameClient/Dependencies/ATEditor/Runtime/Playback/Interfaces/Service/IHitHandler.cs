using UnityEngine;

namespace ATEditor
{
    public enum HitMode { Once, Times }

    /// <summary>
    /// 技能伤害检测接口
    /// 战斗系统需实现此接口，用于接收 SkillEditor 的空间检测结果
    /// </summary>
    public interface IHitHandler : IService
    {
        void OnHitDetect(HitData hitData);

        /// <summary>
        /// 允许上层战斗系统根据特定的战斗机制（如拼刀契约）追加命中目标
        /// </summary>
        void AppendExtraHitTargets(GameObject deployer, System.Collections.Generic.List<Collider> outHits) { }
    }

    public struct HitData
    {
        public GameObject deployer;
        public Vector3 hitBoxCenter;
        public Collider[] targetsCollilders;

        // 命中效果配置 ID（查表用）
        public int hitEffectId;
        public StrikeSettings[] strikes;
        public float[] strikeOffsets;

        public void ApplyStrike(StrikeSettings item)
        {
            hitEffectId = item.hitEffectId;
            enableHitStop = item.enableHitStop;
            hitStopDuration = item.hitStopDuration;
            hitStopScale = item.hitStopScale;
            hitVFXPrefab = item.hitVFXPrefab;
            hitVFXHeight = item.hitVFXHeight;
            hitVFXScale = item.hitVFXScale;
            hitAudioClip = item.hitAudioClip;
            hitStunDuration = item.hitStunDuration;
            followTarget = item.followTarget;
        }

        // 同一片段可以重复检测，每轮又可能派生多次打击。
        public string sourceClipId;
        public int detectionRound;

        // 受击方向控制
        public HitDirectionMode hitDirectionMode;
        public Vector2 customHitDirection;
        public Vector3 customWorldDirection;

        // 命中模式
        public HitMode hitMode;
        public int multiHitCount;
        public float multiHitDuration;

        // 打击反馈参数（来自 DetectConfig）
        public bool enableHitStop;
        public float hitStopDuration;
        public float hitStopScale;
        public GameObject hitVFXPrefab;
        public float hitVFXHeight;
        public UnityEngine.AudioClip hitAudioClip;
        public float hitStunDuration;
        public Vector3 hitVFXScale;
        public bool followTarget;
    }
}
