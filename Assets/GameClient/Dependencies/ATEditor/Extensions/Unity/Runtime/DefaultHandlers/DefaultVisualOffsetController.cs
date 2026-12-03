using System;
using UnityEngine;

namespace ATEditor
{
    /// <summary>从原表现组件提取的模型位移／偏航补偿；只操作相对绑定姿态的附加偏移。</summary>
    internal sealed class DefaultVisualOffsetController : IDisposable
    {
        private readonly Transform _visual;
        private readonly Vector3 _basePosition;
        private readonly Quaternion _baseRotation;
        private Vector3 _offset;
        public DefaultVisualOffsetController(Transform visual)
        {
            _visual = visual;
            _basePosition = visual.localPosition;
            _baseRotation = visual.localRotation;
        }
        public void ApplyDelta(Vector3 worldDelta, Quaternion rootRotation, MotionWindowVisualOffsetMode mode, bool recovering)
        {
            if (_visual == null) return;
            if (recovering) { Recover(worldDelta, 0f); return; }
            var local = Quaternion.Inverse(rootRotation) * worldDelta;
            if (mode != MotionWindowVisualOffsetMode.X && mode != MotionWindowVisualOffsetMode.XZ) local.x = 0f;
            if (mode != MotionWindowVisualOffsetMode.Z && mode != MotionWindowVisualOffsetMode.XZ) local.z = 0f;
            local.y = 0f;
            var delta = rootRotation * local;
            _offset += _visual.parent.InverseTransformVector(delta);
            _visual.localPosition = _basePosition + _offset;
        }
        // 与原效果一致：只接受朝原点的动画分量，再叠加指定速度；不把碰撞差值当作视觉位移。
        public void Recover(Vector3 worldDelta, float distance)
        {
            if (_visual == null) return;
            var worldOffset = _visual.parent.TransformVector(_offset);
            float length = worldOffset.magnitude;
            if (length <= 0.000001f) { ResetPosition(); return; }
            var direction = -worldOffset / length;
            float travel = Mathf.Min(length, Mathf.Max(0f, Vector3.Dot(worldDelta, direction)) + Mathf.Max(0f, distance));
            _offset += _visual.parent.InverseTransformVector(direction * travel);
            _visual.localPosition = _basePosition + _offset;
        }
        public void SetYaw(float degrees)
        {
            if (_visual != null) _visual.localRotation = Quaternion.Euler(0f, degrees, 0f) * _baseRotation;
        }
        public void ResetPosition()
        {
            _offset = Vector3.zero;
            if (_visual != null) _visual.localPosition = _basePosition;
        }
        public void Dispose()
        {
            ResetPosition();
            if (_visual != null) _visual.localRotation = _baseRotation;
        }
    }
}
