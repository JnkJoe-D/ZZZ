// 复制来源：ATAdapters/Service/ATTransformHandler.cs；仅在本副本替换新输入／目标接点。
using ATEditor;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    public class TimelineTransformHandler : ITransformHandler, IRootMotionSource, IMotionAlignmentDirectionSource
    {
        private readonly CharacterEntity _entity;
        private readonly MovementInput _movement;
        private readonly IATTargetFinder _targetFinder;

        public TimelineTransformHandler(CharacterEntity entity, MovementInput movement, IATTargetFinder targetFinder)
        {
            _entity = entity;
            _movement = movement;
            _targetFinder = targetFinder;
        }

        public System.IDisposable Bind(System.Action<Vector3, Quaternion> consume, System.Func<bool> allowAnimationRootMotion)
        {
            if (_entity.MovementComponent is not MovementComponent movement)
                throw new System.InvalidOperationException("内置运动接入需要原 MovementComponent 采样端。");
            return movement.BindRootMotion(consume, allowAnimationRootMotion);
        }

        public Vector3 GetAlignmentDirection()
        {
            if (_movement == null || !_movement.HasRawMoveInput) return Vector3.zero;
            return _entity.MovementComponent.CalculateWorldDirection(_movement.Raw);
        }

        public void Move(Vector3 delta)
        {
            _entity.MovementComponent?.Move(delta);
        }

        public void SetPosition(Vector3 position)
        {
            if (_entity == null) return;

            var cc = _entity.GetComponent<CharacterController>();
            if (cc != null && cc.enabled)
            {
                cc.enabled = false;
                _entity.transform.position = position;
                cc.enabled = true;
                Physics.SyncTransforms();
            }
            else
            {
                _entity.transform.position = position;
            }
        }

        public Vector3 GetPosition()
        {
            return _entity.transform.position;
        }

        public Transform GetTarget()
        {
            return _entity != null ? _targetFinder.FindTarget(_entity.gameObject) : null;
        }

        public float GetRadius()
        {
            return _entity != null && _entity.MovementComponent != null ? _entity.MovementComponent.CharacterRadius : 0.5f;
        }

        public float GetTargetRadius()
        {
            var target = GetTarget();
            if (target != null)
            {
                var cc = target.GetComponent<CharacterController>();
                if (cc != null) return cc.radius + cc.skinWidth;
            }
            return 0.5f;
        }

        public float GetHeight()
        {
            var cc = _entity.GetComponent<CharacterController>();
            if (cc != null) return cc.height;
            return 2.0f;
        }

        public Vector3 GetCenter()
        {
            var cc = _entity.GetComponent<CharacterController>();
            if (cc != null) return cc.center;
            return new Vector3(0f, 1.0f, 0f);
        }

        public Collider GetCollider()
        {
            return _entity.GetComponent<Collider>();
        }

        public Collider GetTargetCollider()
        {
            var target = GetTarget();
            return target != null ? target.GetComponent<Collider>() : null;
        }

        public void SetExcludeLayers(LayerMask mask)
        {
            var cc = _entity.GetComponent<CharacterController>();
            if (cc != null) cc.excludeLayers = mask;
        }

        public LayerMask GetExcludeLayers()
        {
            var cc = _entity.GetComponent<CharacterController>();
            return cc != null ? cc.excludeLayers : (LayerMask)0;
        }

        public void SetRotation(Quaternion rotation)
        {
            _entity.transform.rotation = rotation;
        }

        public void RotateTowards(Quaternion targetRotation, float speed)
        {
            // 优先使用 MovementComponent 的 TurnSpeed 如果 speed 为默认
            float finalSpeed = speed > 0 ? speed : (_entity.MovementComponent)?.TurnSpeed ?? 15f;
            float dt = _entity != null && _entity.Clock != null ? _entity.Clock.DeltaTime : Time.deltaTime;
            _entity.transform.rotation = Quaternion.Slerp(_entity.transform.rotation, targetRotation, dt * finalSpeed);
        }

        public Quaternion GetRotation()
        {
            return _entity.transform.rotation;
        }

        public void RotateTo(Vector3 worldDirection, float speed = -1f, Vector3 localOffset = default)
        {
            float dt = _entity != null && _entity.Clock != null ? _entity.Clock.DeltaTime : Time.deltaTime;
            _entity.MovementComponent?.RotateTo(worldDirection, speed, localOffset, dt);
        }

        public void RotateToImmediately(Vector3 worldDirection, Vector3 localOffset = default)
        {
            _entity.MovementComponent?.RotateToImmediately(worldDirection, localOffset);
        }

        public void FaceTo(Vector3 direction, float speed = -1f, Vector3 localOffset = default)
        {
            _entity.MovementComponent?.FaceTo(direction, speed, localOffset);
        }

        public void FaceToImmediately(Vector3 direction, Vector3 localOffset = default)
        {
            _entity.MovementComponent?.FaceToImmediately(direction, localOffset);
        }

        public void FaceToTarget(Transform target, float speed = -1f, Vector3 localOffset = default)
        {
            _entity.MovementComponent?.FaceToTarget(target, speed, localOffset);
        }

        public void FaceToTargetImmediately(Transform target, Vector3 localOffset = default)
        {
            _entity.MovementComponent?.FaceToTargetImmediately(target, localOffset);
        }

        public Vector3 GetInputDirection(bool withCamera)
        {
            if (_movement != null)
            {
                Vector2 input = _movement.Smoothed;
                if (input.sqrMagnitude < 0.001f) return Vector3.zero;

                if (withCamera && _entity.MovementComponent != null)
                {
                    return _entity.MovementComponent.CalculateWorldDirection(input);
                }

                return new Vector3(input.x, 0, input.y).normalized;
            }

            return Vector3.zero;
        }
        public Vector3 GetCameraDirection()
        {
            return _entity?.MovementComponent?.GetCameraDirection() ?? _entity.transform.forward;
        }
    }
}
