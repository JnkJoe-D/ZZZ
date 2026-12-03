using System;
using System.Diagnostics;
using cfg;
using ATEditor;
using UnityEngine;

namespace Game.GamePlay
{
    [RequireComponent(typeof(CharacterController))]
    public class MovementComponent : MonoBehaviour, IMovementComponent
    {
        private CharacterController _cc;
        private CharacterEntity _entity;
        private Animator _animator;
        private MotionConnection _motionConnection;
        private bool _externalMotionMode;
        public bool UsesExternalRootMotion => _externalMotionMode;
        public bool HasRootMotionConsumer => _motionConnection != null;

        /// <summary>显式交接采样结果；旧角色不调用此入口，保持原运动路径。</summary>
        public IDisposable BindRootMotion(Action<Vector3, Quaternion> consume, Func<bool> allowAnimationRootMotion)
        {
            if (consume == null) throw new ArgumentNullException(nameof(consume));
            if (_motionConnection != null) throw new InvalidOperationException("同一运动组件只能连接一个根运动消费者。");
            _externalMotionMode = true;
            filterMode = MotionWindowLocalDeltaFilterMode.None;
            _collisionMode = RootMotionCollisionMode.DefaultSlide;
            _currentRotationFilter = null;
            _accumulatedYaw = 0f;
            _yawDirectionSign = 0;
            return _motionConnection = new MotionConnection(this, consume, allowAnimationRootMotion);
        }

        private sealed class MotionConnection : IDisposable
        {
            private readonly MovementComponent _owner;
            public readonly Action<Vector3, Quaternion> Consume;
            public readonly Func<bool> AllowAnimation;
            public MotionConnection(MovementComponent owner, Action<Vector3, Quaternion> consume, Func<bool> allowAnimation)
            { _owner = owner; Consume = consume; AllowAnimation = allowAnimation; }
            public void Dispose()
            {
                if (_owner != null && ReferenceEquals(_owner._motionConnection, this))
                    _owner._motionConnection = null;
                // 外部模式不隐式退回旧过滤；无消费者期间只保留原重力。
            }
        }

        private IVisualOffsetPresenter _visualOffsetPresenter;
        private IVisualOffsetPresenter VisualOffsetPresenter => 
            _visualOffsetPresenter ??= GetComponent<IVisualOffsetPresenter>();

        public CharacterEntity OwnerEntity => _entity;

        public float TurnSpeed = 15f;
        float IMovementComponent.TurnSpeed
        {
            get => TurnSpeed;
            set => TurnSpeed = value;
        }

        public float Gravity => -9.81f;
        public float GravityScale = 1.0f;
        public float PushResistance = 0f;
        public CharacterController CharacterController => _cc;

        public float CharacterRadius => _cc != null ? _cc.radius + _cc.skinWidth : 0.5f;

        public float CharacterHeight => _cc != null ? _cc.height : 2.0f;

        public Vector3 Velocity => _cc != null ? _cc.velocity : Vector3.zero;

        private float _verticalVelocity;
        public float VerticalVelocity => _verticalVelocity;

        public void ResetVerticalVelocity()
        {
            _verticalVelocity = 0f;
        }

        public void SetVerticalVelocity(float velocity)
        {
            _verticalVelocity = velocity;
        }

        MotionWindowLocalDeltaFilterMode filterMode = MotionWindowLocalDeltaFilterMode.None;
        private RootMotionCollisionMode _collisionMode = RootMotionCollisionMode.DefaultSlide;
        private LayerMask _obstacleMask = ~0;
        
        [SerializeField] private float _rootMotionSkin = 0.01f;

        // --- 根运动旋转过滤与对齐状态 ---
        private RotationFilterClip _currentRotationFilter;
        private Quaternion _rotationFilterEnterRotation = Quaternion.identity;
        private float _accumulatedYaw = 0f;
        private int _yawDirectionSign = 0;

        public void OnComponentInit(CharacterEntity owner)
        {
            _entity = owner;
            if (_visualOffsetPresenter == null)
            {
                _visualOffsetPresenter = GetComponent<IVisualOffsetPresenter>();
            }
            if (owner != null && owner.Config != null)
            {
                ApplyCapsuleConfig(owner.Config);
            }
        }

        public void OnComponentSpawn()
        {
            ResetVisualOffset();
            ResetVerticalVelocity();
        }

        public void OnComponentDespawn()
        {
            _motionConnection?.Dispose();
            ResetVisualOffset();
            ResetVerticalVelocity();
            ClearRotationFilter();
        }

        private void Awake()
        {
            _visualOffsetPresenter = GetComponent<IVisualOffsetPresenter>();

            _cc = gameObject.GetComponent<CharacterController>();
            if (_cc == null)
            {
                _cc = gameObject.AddComponent<CharacterController>();
            }
            ApplyDefaultCapsuleSettings();

            _animator = GetComponent<Animator>();
            if (_animator == null)
            {
                _animator = GetComponentInChildren<Animator>();
            }

            if (_animator != null)
            {
                _animator.applyRootMotion = true;
            }
        }

        private void ApplyDefaultCapsuleSettings()
        {
            if (_cc == null) return;
            _cc.height = 1.6f;
            _cc.radius = 0.3f;
            _cc.center = new Vector3(0f, 0.8f, 0f);
            _cc.skinWidth = 0.015f;
            _cc.minMoveDistance = 0f;
            _cc.excludeLayers = LayerMask.GetMask("Player");
        }

        public void ApplyCapsuleConfig(CharacterConfigAsset config)
        {
            if (_cc == null || config == null) return;
            float height = config.GroundHeight > 0f ? config.GroundHeight : 1.6f;
            float radius = config.GroundRadius > 0f ? config.GroundRadius : 0.3f;
            _cc.height = height;
            _cc.radius = radius;
            _cc.center = new Vector3(0f, height * 0.5f, 0f);
        }

        private void OnDisable()
        {
            _motionConnection?.Dispose();
            ResetVisualOffset();
            ResetVerticalVelocity();
        }

        public void ResetVisualOffset()
        {
            if (!_externalMotionMode) VisualOffsetPresenter?.ResetVisualOffset();
        }

        public void Init(CharacterEntity entity)
        {
            _entity = entity;
            if (entity != null && entity.Config != null)
            {
                ApplyCapsuleConfig(entity.Config);
            }
        }

        public void Move(Vector3 moveDelta)
        {
            if (_cc != null && _cc.enabled)
            {
                _cc.Move(moveDelta);
                return;
            }

            transform.position += moveDelta;
        }

        [Header("Root Motion")]
        public bool EnableRootMotion = true;

        private bool _resetAnimationSample;

        /// <summary>从已有世界位姿恢复到动画中途时，下一次采样仅建立根运动基准。重力继续推进。</summary>
        public void ResetAnimationSample() => _resetAnimationSample = true;

        private void OnAnimatorMove()
        {
            if (_animator == null)
            {
                return;
            }

            Vector3 deltaPosition = Vector3.zero;
            Quaternion deltaRotation = Quaternion.identity;
            
            var connection = _motionConnection;
            bool includeAnimation = !_externalMotionMode || connection != null && (connection.AllowAnimation?.Invoke() ?? true);
            if (_animator.applyRootMotion && EnableRootMotion && includeAnimation && !_resetAnimationSample)
            {
                deltaPosition = _animator.deltaPosition;
                deltaRotation = _animator.deltaRotation;
            }

            _resetAnimationSample = false;

            // --- 标准重力与贴地物理运动学解算（使用实体专属时钟有效流速与引擎原生帧步长） ---
            if (_cc != null && _cc.enabled)
            {
                // OnAnimatorMove 属于 Unity 原生每帧物理驱动，基准步长为 Time.deltaTime
                // 必须乘以宿主实体的私有时钟流速 EffectiveScale，保证慢动作/顿帧下位移与动画严格同步，杜绝太空步
                float effectiveScale = _entity != null && _entity.Clock != null ? _entity.Clock.EffectiveScale : 1.0f;
                float scaledDelta = Time.deltaTime * effectiveScale;

                if (_cc.isGrounded)
                {
                    // 接地且垂直速度向下时，保持持续向下的贴地吸附速度（-2.0f m/s），防止浮空与 isGrounded 判定抖动
                    if (_verticalVelocity < 0f)
                    {
                        _verticalVelocity = -2.0f;
                    }
                }
                else if (effectiveScale > 0f)
                {
                    // 自由落体自由下落：v_y = v_0 + g * dt
                    _verticalVelocity += (Gravity * GravityScale) * scaledDelta;
                }

                deltaPosition.y += _verticalVelocity * scaledDelta;
            }

            if (_externalMotionMode)
            {
                if (connection != null) connection.Consume(deltaPosition, deltaRotation);
                else if (deltaPosition.sqrMagnitude > 0f) Move(deltaPosition);
                return;
            }

            ApplyRootMotion(deltaPosition);

            if (_animator.applyRootMotion && deltaRotation != Quaternion.identity)
            {
                ApplyRootRotation(deltaRotation);
            }
        }

        private void ApplyRootMotion(Vector3 deltaPosition)
        {
            // XZ 变化分量
            Vector3 horizontalDelta = Vector3.ProjectOnPlane(deltaPosition, Vector3.up);
            // Y 变化分量
            Vector3 verticalDelta = Vector3.up * deltaPosition.y;
            // XZ 转局部变化分量
            Vector3 rawLocalDelta = transform.InverseTransformDirection(horizontalDelta);
            // 尝试过滤 XZ 局部变化分量
            Vector3 filteredLocalDelta = ApplyMotionWindowFilter(rawLocalDelta);
            
            // 转回世界变化分量，并执行碰撞约束检测
            Vector3 desiredWorldDelta = transform.TransformDirection(filteredLocalDelta);
            Vector3 allowedWorldDelta = ResolveRootMotionCollision(desiredWorldDelta);

            Vector3 finalDelta = allowedWorldDelta + verticalDelta;
            if (finalDelta.sqrMagnitude > 0.000001f)
            {
                if (_cc != null && _cc.enabled)
                {
                    _cc.Move(finalDelta);
                }
                else
                {
                    transform.position += finalDelta;
                }
            }
    
            // 尝试应用视觉模型偏移 (依然使用未经约束的 rawLocalDelta，以产生受到阻挡时挤压的视觉效果)
            ApplyVisualOffset(rawLocalDelta);
        }

        private Vector3 ApplyMotionWindowFilter(Vector3 localDelta)
        {
            if (filterMode == MotionWindowLocalDeltaFilterMode.None)
            {
                return localDelta;
            }

            switch (filterMode)
            {
                case MotionWindowLocalDeltaFilterMode.ZeroLocalX:
                    localDelta.x = 0f;
                    break;
                case MotionWindowLocalDeltaFilterMode.ZeroLocalZ:
                    localDelta.z = 0f;
                    break;
                case MotionWindowLocalDeltaFilterMode.ZeroLocalXZ:
                    localDelta.x = 0f;
                    localDelta.z = 0f;
                    break;
            }

            return localDelta;
        }

        private Vector3 ResolveRootMotionCollision(Vector3 desiredWorldDelta)
        {
            if (_collisionMode == RootMotionCollisionMode.DefaultSlide ||
                _collisionMode == RootMotionCollisionMode.IgnorePreCheck)
            {
                return desiredWorldDelta;
            }

            float distance = desiredWorldDelta.magnitude;
            if (distance <= 0.000001f)
                return Vector3.zero;

            Vector3 direction = desiredWorldDelta / distance;

            if (!CapsuleCastMotion(direction, distance, out RaycastHit hit))
                return desiredWorldDelta;

            float allowedDistance = Mathf.Max(0f, hit.distance - _rootMotionSkin);
            return direction * allowedDistance;
        }

        private bool CapsuleCastMotion(Vector3 direction, float distance, out RaycastHit hit)
        {
            if (_cc == null)
            {
                hit = new RaycastHit();
                return false;
            }
            GetCCCapsuleEndpoints(out Vector3 p1, out Vector3 p2, out float radius);
            return Physics.CapsuleCast(p1, p2, radius, direction, out hit, distance,
                _obstacleMask, QueryTriggerInteraction.Ignore);
        }

        private void GetCCCapsuleEndpoints(out Vector3 p1, out Vector3 p2, out float radius)
        {
            Vector3 center = transform.TransformPoint(_cc.center);
            // 半径自适应：用 CC 的 radius 减去 skinWidth，确保不会因为贴合造成假阳性
            radius = Mathf.Max(0.01f, _cc.radius - _cc.skinWidth);
            float height = Mathf.Max(_cc.height, radius * 2f);
            float halfH = Mathf.Max(0f, height * 0.5f - radius);
            Vector3 up = transform.up;
            p1 = center + up * halfH;
            p2 = center - up * halfH;
        }

        private void ApplyVisualOffset(Vector3 rawLocalDelta)
        {
            VisualOffsetPresenter?.ApplyVisualOffset(rawLocalDelta);
        }

        public void SetVisualRecover(bool active, float speed = 0f)
        {
            VisualOffsetPresenter?.SetVisualRecover(active, speed);
        }

        public void SetFilterMode(MotionWindowLocalDeltaFilterMode filterMode)
        {
            this.filterMode = filterMode; 
        }

        public void SetCollisionMode(RootMotionCollisionMode mode)
        {
            _collisionMode = mode;
        }

        public void SetObstacleMask(LayerMask mask)
        {
            _obstacleMask = mask;
        }

        public void SetVisualOffsetMode(MotionWindowVisualOffsetMode visualOffsetMode)
        {
            VisualOffsetPresenter?.SetVisualOffsetMode(visualOffsetMode);
        }

        public void SetVisualRotationOffset(float yawOffset)
        {
            VisualOffsetPresenter?.SetVisualRotationOffset(yawOffset);
        }

        public void ResetVisualRotationOffset()
        {
            VisualOffsetPresenter?.ResetVisualRotationOffset();
        }

        public void SetRotationFilter(RotationFilterClip clipData)
        {
            _currentRotationFilter = clipData;
            _rotationFilterEnterRotation = transform.rotation;
            _accumulatedYaw = 0f;
            _yawDirectionSign = 0;
        }

        public void ClearRotationFilter()
        {
            if (_currentRotationFilter != null)
            {
                // 注意：在过滤全开（全部勾选）或水平转向 Y 轴被过滤时，必须彻底禁止退出对齐吸附，
                // 否则末尾的强制吸附会导致过渡到下一个动作时的严重姿态跳变与逻辑异常。
                bool isRotationSuppressed = _currentRotationFilter.axisMask.IsAllAxesFiltered || _currentRotationFilter.axisMask.FilterY;
                if (!isRotationSuppressed)
                {
                    ApplyExitAlignment(_currentRotationFilter);
                }
            }
            _currentRotationFilter = null;
            _accumulatedYaw = 0f;
            _yawDirectionSign = 0;
        }

        private void ApplyRootRotation(Quaternion deltaRotation)
        {
            if (_currentRotationFilter == null)
            {
                transform.rotation *= deltaRotation;
                return;
            }

            var clip = _currentRotationFilter;

            // 1. 轴向全过滤短路保护：过滤全开时彻底禁止一切根旋转与增量计算
            if (clip.axisMask.IsAllAxesFiltered)
            {
                return;
            }

            // 2. 提取局部旋转增量角
            Vector3 deltaEuler = deltaRotation.eulerAngles;
            float deltaPitch = Mathf.DeltaAngle(0f, deltaEuler.x);
            float deltaYaw = Mathf.DeltaAngle(0f, deltaEuler.y);
            float deltaRoll = Mathf.DeltaAngle(0f, deltaEuler.z);

            if (clip.axisMask.FilterX) deltaPitch = 0f;
            if (clip.axisMask.FilterZ) deltaRoll = 0f;
            if (clip.axisMask.FilterY) deltaYaw = 0f;

            // 3. 单向单调锁定（针对水平偏航 Yaw）
            if (clip.lockToSingleDirection && Mathf.Abs(deltaYaw) > 0.0001f)
            {
                if (_yawDirectionSign == 0)
                {
                    if (Mathf.Abs(deltaYaw) > 0.01f)
                    {
                        _yawDirectionSign = deltaYaw > 0f ? 1 : -1;
                    }
                }
                else
                {
                    // 若当前增量与主掉头方向相反（反向晃动），直接滤除
                    if ((_yawDirectionSign > 0 && deltaYaw < 0f) || (_yawDirectionSign < 0 && deltaYaw > 0f))
                    {
                        deltaYaw = 0f;
                    }
                }
            }

            // 4. 最大累计旋转角度截断（防止转过头或后半段左右晃动）
            if (clip.enableMaxAngleLimit && clip.maxAccumulatedAngle > 0f && Mathf.Abs(deltaYaw) > 0.0001f)
            {
                float currentAbs = Mathf.Abs(_accumulatedYaw);
                if (currentAbs >= clip.maxAccumulatedAngle)
                {
                    deltaYaw = 0f;
                }
                else
                {
                    float nextAbs = Mathf.Abs(_accumulatedYaw + deltaYaw);
                    if (nextAbs > clip.maxAccumulatedAngle)
                    {
                        float allowedDelta = (clip.maxAccumulatedAngle - currentAbs) * Mathf.Sign(deltaYaw != 0f ? deltaYaw : (_yawDirectionSign != 0 ? _yawDirectionSign : 1));
                        deltaYaw = allowedDelta;
                        _accumulatedYaw = clip.maxAccumulatedAngle * Mathf.Sign(_accumulatedYaw != 0f ? _accumulatedYaw : (_yawDirectionSign != 0 ? _yawDirectionSign : 1));
                    }
                    else
                    {
                        _accumulatedYaw += deltaYaw;
                    }
                }
            }
            else
            {
                _accumulatedYaw += deltaYaw;
            }

            // 5. 组合并应用最终过滤后的增量
            Quaternion finalDeltaRot = Quaternion.Euler(deltaPitch, deltaYaw, deltaRoll);
            if (finalDeltaRot != Quaternion.identity)
            {
                transform.rotation *= finalDeltaRot;
            }
        }

        private void ApplyExitAlignment(RotationFilterClip clip)
        {
            if (clip == null || clip.exitAlignMode == RotationExitAlignMode.None) return;

            Quaternion targetRotation = transform.rotation;

            if (clip.exitAlignMode == RotationExitAlignMode.SnapToRelativeTarget)
            {
                float signedTargetYaw = (_yawDirectionSign >= 0 ? 1f : -1f) * clip.targetRelativeYaw;
                targetRotation = _rotationFilterEnterRotation * Quaternion.Euler(0f, signedTargetYaw, 0f);
            }
            else if (clip.exitAlignMode == RotationExitAlignMode.SnapToInputDirection)
            {
                if (_entity is RoleEntity role && role.InputProvider != null && role.InputProvider.HasRawMoveInput())
                {
                    Vector2 rawInput = role.InputProvider.GetRawMovementDirection();
                    Vector3 worldDir = CalculateWorldDirection(rawInput);
                    if (worldDir.sqrMagnitude > 0.001f)
                    {
                        targetRotation = Quaternion.LookRotation(worldDir, Vector3.up);
                    }
                }
            }

            // 统一确保俯仰与翻滚归零
            Vector3 euler = targetRotation.eulerAngles;
            targetRotation = Quaternion.Euler(0f, euler.y, 0f);
            transform.rotation = targetRotation;
        }

        public void RotateTo(Vector3 worldDirection, float speed = -1f, Vector3 localOffset = default, float dt = -1f)
        {
            if (worldDirection.sqrMagnitude > 0.001f)
            {
                speed = speed == -1f ? TurnSpeed : (speed > 0 ? speed : TurnSpeed);
                if (dt <= 0f)
                {
                    dt = _entity != null && _entity.Clock != null ? _entity.Clock.DeltaTime : Time.deltaTime;
                }
                Quaternion targetRotation = Quaternion.LookRotation(worldDirection) * Quaternion.Euler(localOffset);
                transform.rotation = Quaternion.Slerp(transform.rotation, targetRotation, dt * speed);
            }
        }

        public void RotateToImmediately(Vector3 worldDirection, Vector3 localOffset = default)
        {
            if (worldDirection.sqrMagnitude > 0.001f)
            {
                transform.rotation = Quaternion.LookRotation(worldDirection) * Quaternion.Euler(localOffset);
            }
        }

        public void FaceTo(Vector2 inputDir, float speed = -1f, Vector3 localOffset = default)
        {
            Vector3 lookDirection = CalculateWorldDirection(inputDir);
            RotateTo(lookDirection, speed, localOffset);
        }

        public void FaceTo(Vector3 worldDir, float speed = -1f, Vector3 localOffset = default)
        {
            RotateTo(worldDir, speed, localOffset);
        }

        public void FaceToImmediately(Vector2 inputDir, Vector3 localOffset = default)
        {
            Vector3 lookDirection = CalculateWorldDirection(inputDir);
            RotateToImmediately(lookDirection, localOffset);
        }

        public void FaceToImmediately(Vector3 worldDir, Vector3 localOffset = default)
        {
            RotateToImmediately(worldDir, localOffset);
        }

        public void FaceToTarget(Transform target, float speed = -1f, Vector3 localOffset = default)
        {
            if (target == null) return;

            Vector3 direction = target.position - transform.position;
            direction.y = 0f;
            RotateTo(direction, speed, localOffset);
        }

        public void FaceToTargetImmediately(Transform target, Vector3 localOffset = default)
        {
            if (target == null) return;

            Vector3 direction = target.position - transform.position;
            direction.y = 0f;
            RotateToImmediately(direction, localOffset);
        }

        public Vector3 CalculateWorldDirection(Vector2 inputDir)
        {
            if (_entity is RoleEntity role && role.CameraController != null)
            {
                Vector3 camForward = role.CameraController.GetForward();
                Vector3 camRight = role.CameraController.GetRight();
                return (camForward * inputDir.y + camRight * inputDir.x).normalized;
            }

            return new Vector3(inputDir.x, 0f, inputDir.y).normalized;
        }
        public Vector3 GetCameraDirection()
        {
            if (_entity is RoleEntity role && role.CameraController != null)
            {
                return role.CameraController.GetForward();
            }

            return transform.forward;
        }

        public bool IsGrounded
        {
            get
            {
                if (_cc != null)
                {
                    return _cc.isGrounded;
                }

                return true;
            }
        }
    }
}
