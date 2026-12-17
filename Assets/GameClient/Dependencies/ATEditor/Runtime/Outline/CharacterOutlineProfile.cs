using System;
using UnityEngine;

namespace ATEditor
{
    // 视觉资产只申请表现，不持有或推进战斗状态。
    public abstract class CharacterVisualProfile : ScriptableObject
    {
        public abstract IDisposable Play(GameObject owner);
    }

    [CreateAssetMenu(menuName = "战斗/角色描边")]
    public sealed class CharacterOutlineProfile : CharacterVisualProfile
    {
        [InspectorName("描边颜色"), ColorUsage(true, true)] public Color color = Color.white;
        [InspectorName("宽度（像素）"), Range(1, 8)] public float width = 3;
        [InspectorName("亮度"), Min(0)] public float intensity = 1.2f;
        [InspectorName("优先级")] public int priority = 100;
        [InspectorName("淡入秒数"), Min(0)] public float fadeIn = .02f;
        [InspectorName("淡出秒数"), Min(0)] public float fadeOut = .04f;
        [InspectorName("呼吸频率（0 关闭）"), Min(0)] public float frequency;
        [InspectorName("呼吸最低强度"), Range(0, 1)] public float minimum = .6f;
        [InspectorName("包含武器")] public bool weapons = true;

        [Range(0, 2), InspectorName("表面边缘发光")] public float rim;
        [Range(0, 64), InspectorName("散射粒子数")] public int sparks;
        [InspectorName("散射中心偏移")] public Vector3 sparkOffset = Vector3.up;

        public override IDisposable Play(GameObject owner) => CharacterOutlineController.Play(owner, this);
    }
}
