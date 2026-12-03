using System;
using ATEditor;
using Game.GamePlay.ActionSystemIntegration;
using UnityEngine;

namespace Game.GamePlay.Online
{
    /// <summary>时间轴读取可见位姿，位姿写入统一由网络快照处理。</summary>
    internal sealed class NetworkActionTimelineServices : ITransformHandler, IRootMotionSource, IAttackDetectionHandler, IDisposable
    {
        private readonly Transform _model;
        private readonly Transform _camera;
        private readonly MovementInput _movement;

        public NetworkActionTimelineServices(Transform model, MovementInput movement, Transform camera)
        {
            _model = model;
            _movement = movement;
            _camera = camera;
        }

        public object Provide(Type service, GameObject owner) =>
            service == typeof(ITransformHandler) || service == typeof(IRootMotionSource) ||
            service == typeof(IAttackDetectionHandler) ? this : null;

        public Vector3 GetPosition() => _model.position;
        public Quaternion GetRotation() => _model.rotation;
        public Transform GetTarget() => null;
        public float GetRadius() => 0f;
        public float GetTargetRadius() => 0f;
        public float GetHeight() => 0f;
        public Vector3 GetCenter() => Vector3.zero;
        public Collider GetCollider() => null;
        public Collider GetTargetCollider() => null;
        public LayerMask GetExcludeLayers() => 0;
        public Vector3 GetCameraDirection()
        {
            return HorizontalForward(_camera);
        }

        public Vector3 GetInputDirection(bool withCamera)
        {
            var direction = _movement.Raw;
            if (withCamera) direction = ProjectMoveDirection(direction, _camera);
            return new Vector3(direction.x, 0f, direction.y);
        }

        internal static Vector2 ProjectMoveDirection(Vector2 direction, Transform camera)
        {
            var forward = HorizontalForward(camera);
            var world = Vector3.Cross(Vector3.up, forward) * direction.x + forward * direction.y;
            return new Vector2(world.x, world.z);
        }

        private static Vector3 HorizontalForward(Transform camera) =>
            camera == null ? Vector3.forward : Vector3.ProjectOnPlane(camera.forward, Vector3.up).normalized;

        // 服务器拥有模型的世界位姿，网络试点只播放动作的表现。
        public void Move(Vector3 delta) { }
        public void SetPosition(Vector3 position) { }
        public void SetRotation(Quaternion rotation) { }
        public void RotateTowards(Quaternion targetRotation, float speed) { }
        public void RotateTo(Vector3 worldDirection, float speed, Vector3 localOffset) { }
        public void RotateToImmediately(Vector3 worldDirection, Vector3 localOffset) { }
        public void FaceTo(Vector3 direction, float speed, Vector3 localOffset) { }
        public void FaceToImmediately(Vector3 direction, Vector3 localOffset) { }
        public void FaceToTarget(Transform target, float speed, Vector3 localOffset) { }
        public void FaceToTargetImmediately(Transform target, Vector3 localOffset) { }
        public void SetExcludeLayers(LayerMask mask) { }

        public IDisposable Bind(Action<Vector3, Quaternion> consume, Func<bool> allowAnimationRootMotion) => this;
        public void Dispose() { }
        public IAttackDetectionWindow OpenWindow(ProcessContext context, AttackClip clip) => null;
    }
}
