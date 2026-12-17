using Cinemachine;
using UnityEngine;

namespace Game.Presentation
{
    /// <summary>仅修正共享虚拟相机的最终输出。常规跟随和 POV 始终在底层运行，退出时回到实时机位。</summary>
    internal sealed class FullBodyCloseup : CinemachineExtension
    {
        // 在角色侧缓存骨骼。避开武器、尾巴和特效的包围盒，保留视觉根运动。
        internal sealed class Subject
        {
            internal readonly Transform Root;
            internal readonly Transform[] Bones = new Transform[13];

            internal Subject(Transform root)
            {
                Root = root;
                foreach (var bone in root.GetComponentsInChildren<Transform>(true))
                {
                    int index = bone.name switch
                    {
                        "Bip001 Head" => 0, "Bip001 L Foot" => 1, "Bip001 R Foot" => 2,
                        "Bip001 Pelvis" => 3, "Bip001 Spine2" => 4,
                        "Bip001 L Hand" => 5, "Bip001 R Hand" => 6,
                        "Bip001 L Calf" => 7, "Bip001 R Calf" => 8,
                        "Bip001 L Toe0" => 9, "Bip001 R Toe0" => 10,
                        "Bip001 L UpperArm" => 11, "Bip001 R UpperArm" => 12,
                        _ => -1
                    };
                    if (index >= 0 && !Bones[index]) Bones[index] = bone;
                }
            }
        }

        private readonly Vector4[] _points = new Vector4[13];
        private object _owner;
        private Subject _subject;
        private Quaternion _rotation;
        private Vector3 _position;
        private float _fov, _coverage, _returnSeconds, _distance;
        private double _lastSample;
        private double _released;
        private bool _sampled;

        internal void Cut(object owner, Subject subject, float yaw, float pitch, float fov, float coverage, float returnSeconds)
        {
            _owner = owner;
            _subject = subject;
            _rotation = Quaternion.Euler(Mathf.Clamp(pitch, -35, 35), yaw, 0);
            _fov = Mathf.Clamp(fov, 25, 80);
            _coverage = Mathf.Clamp(coverage, .45f, .9f);
            _returnSeconds = Mathf.Clamp(returnSeconds, .05f, .6f);
            _sampled = false;
        }

        internal void Release(object owner, bool immediate)
        {
            if (_owner != owner) return;
            _owner = null;
            _subject = null;
            _released = Time.unscaledTimeAsDouble;
            if (immediate) _sampled = false;
        }

        protected override void PostPipelineStageCallback(CinemachineVirtualCameraBase vcam,
            CinemachineCore.Stage stage, ref CameraState state, float deltaTime)
        {
            if (stage != CinemachineCore.Stage.Finalize || vcam != VirtualCamera) return;
            float weight = 1f;
            if (_subject != null && _subject.Root)
            {
                _position = Fit(state.Lens.Aspect, state.Lens.NearClipPlane);
                _sampled = true;
            }
            else
            {
                if (!_sampled) return;
                // 从末帧姿态回拉。新片段在此期间进入时直接覆盖，无需先恢复一帧。
                float t = (float)(Time.unscaledTimeAsDouble - _released) / _returnSeconds;
                if (t >= 1f)
                {
                    _sampled = false;
                    return;
                }
                weight = 1f - Mathf.SmoothStep(0f, 1f, t);
            }

            state.PositionCorrection = Vector3.Lerp(state.PositionCorrection, _position - state.RawPosition, weight);
            state.OrientationCorrection = Quaternion.Slerp(state.OrientationCorrection,
                Quaternion.Inverse(state.RawOrientation) * _rotation, weight);
            state.Lens.FieldOfView = Mathf.Lerp(state.Lens.FieldOfView, _fov, weight);
            state.Lens.Dutch = Mathf.Lerp(state.Lens.Dutch, 0f, weight);
        }

        private Vector3 Fit(float aspect, float near)
        {
            Vector3 origin = _subject.Root.position;
            Quaternion inverse = Quaternion.Inverse(_rotation);
            int count = 0;
            void Include(Vector3 world, float pad)
            {
                Vector3 p = inverse * (world - origin);
                _points[count++] = new Vector4(p.x, p.y, p.z, pad);
            }

            var bones = _subject.Bones;
            if (bones[0] && bones[1] && bones[2])
            {
                for (int i = 0; i < bones.Length; i++)
                    if (bones[i]) Include(bones[i].position, i == 0 ? .21f : i == 3 || i == 4 ? .17f : .10f);
            }
            else
            {
                Include(origin + Vector3.up * .1f, .1f);
                Include(origin + Vector3.up * 1.55f, .15f);
            }

            // 对每个采样点约束 |x - eye.x| + 半径 <= (z - eye.z) * k。两轴区间都能相交的最近位置即安全距离。
            float ky = Mathf.Tan(_fov * Mathf.Deg2Rad * .5f) * _coverage;
            Vector2 k = new Vector2(ky * Mathf.Max(.1f, aspect), ky);
            Vector2 lo = Vector2.positiveInfinity, hi = Vector2.negativeInfinity;
            float z = -1.15f;
            for (int i = 0; i < count; i++)
            {
                var p = _points[i];
                var radius = Vector2.one * p.w;
                lo = Vector2.Min(lo, new Vector2(p.x, p.y) - radius + k * p.z);
                hi = Vector2.Max(hi, new Vector2(p.x, p.y) + radius - k * p.z);
                z = Mathf.Min(z, p.z - near - p.w);
            }
            z = Mathf.Min(z, Mathf.Min((lo.x - hi.x) / (2 * k.x), (lo.y - hi.y) / (2 * k.y)));
            // 伸展时立即给四肢留空间，收势时缓慢收近，避免连续挥击造成快速变焦。
            double now = Time.unscaledTimeAsDouble;
            float retention = _sampled ? Mathf.Exp(-8f * (float)(now - _lastSample)) : 0f;
            _distance = Mathf.Max(-z, Mathf.Lerp(-z, _distance, retention));
            _lastSample = now;
            z = -_distance;
            Vector2 center = (lo + hi) * .5f;
            // 透视下前后的手脚不等大，在投影平面校正包围框中点，限制在安全区内。
            for (int pass = 0; pass < 3; pass++)
            {
                Vector2 min = Vector2.positiveInfinity, max = Vector2.negativeInfinity;
                Vector2 minSlope = Vector2.zero, maxSlope = Vector2.zero;
                for (int i = 0; i < count; i++)
                {
                    var p = _points[i];
                    var delta = new Vector2(p.x, p.y) - center;
                    var radius = Vector2.one * p.w;
                    float slope = 1f / (p.z - z);
                    Vector2 start = (delta - radius) * slope, end = (delta + radius) * slope;
                    if (start.x < min.x) minSlope.x = slope;
                    if (start.y < min.y) minSlope.y = slope;
                    if (end.x > max.x) maxSlope.x = slope;
                    if (end.y > max.y) maxSlope.y = slope;
                    min = Vector2.Min(min, start);
                    max = Vector2.Max(max, end);
                }
                center = Vector2.Max(hi + k * z, Vector2.Min(lo - k * z, center + (min + max) / (minSlope + maxSlope)));
            }
            return origin + _rotation * new Vector3(center.x, center.y, z);
        }
    }
}
