using ATEditor;
using Game.GamePlay;
using UnityEngine;

namespace Game.Presentation
{
    [CreateAssetMenu(menuName = "战斗/战斗反馈配置")]
    public sealed class CombatFeedbackProfile : ScriptableObject
    {
        [InspectorName("成功状态")] public BuffConfigAsset success;
        [InspectorName("十字闪光")] public CrossFlashParameters flash = CrossFlashParameters.Default;
        [InspectorName("中心偏移")] public Vector3 offset = new(0, 1, 0);
        [InspectorName("附加粒子预制体")] public GameObject particles;
        [InspectorName("音效")] public UnityEngine.AudioClip sound;
        [Min(.01f), InspectorName("镜头时长")] public float duration = .7f;
        [InspectorName("视野增量")] public float fov = 6;
        [Range(0, .3f), InspectorName("拉远比例")] public float pullback = .12f;
        [Min(0), InspectorName("冲击幅度")] public float kick = .045f;
        [InspectorName("视野曲线")] public AnimationCurve fovCurve = Envelope();
        [InspectorName("距离曲线")] public AnimationCurve distanceCurve = Envelope();
        [InspectorName("环境曲线")] public AnimationCurve screenCurve = Envelope();
        [Range(0, 1), InspectorName("暗角")] public float vignette = .55f;
        [Range(0, 1), InspectorName("去饱和")] public float desaturation = .45f;
        [Range(0, .08f), InspectorName("径向模糊")] public float blur = .018f;
        private static AnimationCurve Envelope() => new(new Keyframe(0, 0), new Keyframe(.21f, 1),
            new Keyframe(.5f, 1), new Keyframe(1, 0));
    }
}
