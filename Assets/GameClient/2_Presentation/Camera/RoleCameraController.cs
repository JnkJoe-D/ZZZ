using Cinemachine;
using Game.Framework;
using UnityEngine;
using Game.GamePlay;

namespace Game.Presentation
{
    public class RoleCameraController : MonoBehaviour, ICameraController
    {
        private CinemachineVirtualCameraBase _virtualCamera;
        public CinemachineVirtualCameraBase VirtualCamera => _virtualCamera;

        private RoleEntity _entity;
        private CameraPointBinder _pointBinder;
        private bool _ownsVirtualCameraInstance;
        private CinemachineImpulseSource _impluseSource;

        public void Init(RoleEntity entity)
        {
            SetBindingSource(entity);
            _isInputDisabled = false;
            _isYawLocked = false;
            _isPitchLocked = false;
            ApplyAxisInputState();
        }

        public void EnableInput(bool enable)
        {
            // 如果绑定了角色实体，且该实体并不是当前主控角色（例如待机隐藏的队友），则不应该篡改共享相机的输入状态
            if (_entity != null && !_entity.IsControlActive && !enable)
            {
                return;
            }

            _isInputDisabled = !enable;
            ApplyAxisInputState();
        }

        public void SetCameraActive(bool active)
        {
            if (!active)
            {
                if (_isRecenterActive) StopRecenter(true);
                StopCinematic();
                ReleaseLens();
            }
            if (_virtualCamera == null)
            {
                return;
            }

            if (active)
            {
                RefreshVirtualCameraTargets();
            }

            _virtualCamera.gameObject.SetActive(active);
        }

        public void SnapToPose(Vector3 position, Quaternion rotation)
        {
            if (_virtualCamera == null)
            {
                return;
            }

            _virtualCamera.PreviousStateIsValid = false;
            _virtualCamera.ForceCameraPosition(position, rotation);
        }

        public void AssignVirtualCamera(CinemachineVirtualCameraBase virtualCamera)
        {
            if (_virtualCamera == virtualCamera)
            {
                RefreshVirtualCameraTargets();
                _isInputDisabled = false;
                _isYawLocked = false;
                _isPitchLocked = false;
                ApplyAxisInputState();
                return;
            }

            ReleaseLens();
            ReleaseOwnedVirtualCamera();
            _virtualCamera = virtualCamera;
            _impluseSource = ResolveImpulseSource(virtualCamera);
            RefreshVirtualCameraTargets();
            _isInputDisabled = false;
            _isYawLocked = false;
            _isPitchLocked = false;
            ApplyAxisInputState();
        }

        public void SetBindingSource(RoleEntity entity)
        {
            if (_entity != entity) StopCinematic();
            _entity = entity;
            _pointBinder = entity != null ? entity.GetComponent<CameraPointBinder>() : null;
            RefreshVirtualCameraTargets();
        }

        private Transform MainCamTransform => GameCameraManager.Instance?.MainCameraTransform ?? (UnityEngine.Camera.main != null ? UnityEngine.Camera.main.transform : null);

        public Vector3 GetForward()
        {
            var camTrans = MainCamTransform;
            if (camTrans != null)
            {
                Vector3 forward = camTrans.forward;
                forward.y = 0f;
                return forward.normalized;
            }

            Transform bindingRoot = GetBindingRoot();
            return bindingRoot != null ? bindingRoot.forward : transform.forward;
        }

        public Vector3 GetRight()
        {
            var camTrans = MainCamTransform;
            if (camTrans != null)
            {
                Vector3 right = camTrans.right;
                right.y = 0f;
                return right.normalized;
            }

            Transform bindingRoot = GetBindingRoot();
            return bindingRoot != null ? bindingRoot.right : transform.right;
        }

        public void GenerateImpulse()
        {
            _impluseSource?.GenerateImpulse();
        }

        public void GenerateImpulseWithVelocity(Vector3 velocity, float force, float duration)
        {
            if (_impluseSource == null || !CanDriveLens)
            {
                return;
            }

            var envelope = _impluseSource.m_ImpulseDefinition.m_TimeEnvelope;
            float attack = envelope.m_AttackTime;
            float decay = envelope.m_DecayTime;
            envelope.m_SustainTime = Mathf.Max(0f, duration - attack - decay);
            _impluseSource.m_ImpulseDefinition.m_TimeEnvelope = envelope;
            _impluseSource.GenerateImpulseWithVelocity(velocity * force);
        }

        private BattleCinematic _cinematic;

        public ICinematicPlayback PlayCinematic(GameObject prefab, float localTime)
        {
            if (!isActiveAndEnabled || _entity == null || _entity != TeamManager.Instance.LocalCharacter)
                return null;

            StopCinematic();
            _cinematic = BattleCinematic.Begin(_entity.transform, prefab, localTime);
            return _cinematic;
        }

        private void StopCinematic()
        {
            if (_cinematic != null) _cinematic.Release();
            _cinematic = null;
        }

        private void OnDisable()
        {
            StopCinematic();
            ReleaseLens();
        }

        private void OnDestroy()
        {
            StopCinematic();
            ReleaseOwnedVirtualCamera();
        }

        private void RefreshVirtualCameraTargets()
        {
            if (_virtualCamera == null)
            {
                return;
            }

            _virtualCamera.Follow = GetFollowTarget();
            _virtualCamera.LookAt = GetLookAtTarget();
            _impluseSource = ResolveImpulseSource(_virtualCamera);
        }

        private Transform GetBindingRoot()
        {
            if (_pointBinder != null && _pointBinder.RootTransform != null)
            {
                return _pointBinder.RootTransform;
            }

            return _entity != null ? _entity.transform : transform;
        }

        private Transform GetFollowTarget()
        {
            if (_pointBinder != null && _pointBinder.FollowPoint != null)
            {
                return _pointBinder.FollowPoint;
            }

            return _entity != null ? _entity.transform : transform;
        }

        private Transform GetLookAtTarget()
        {
            if (_pointBinder != null && _pointBinder.LookAtPoint != null)
            {
                return _pointBinder.LookAtPoint;
            }

            return _entity != null ? _entity.transform : transform;
        }

        private void ReleaseOwnedVirtualCamera()
        {
            if (!_ownsVirtualCameraInstance || _virtualCamera == null)
            {
                _ownsVirtualCameraInstance = false;
                return;
            }

            UnityEngine.Object.Destroy(_virtualCamera.gameObject);
            _virtualCamera = null;
            _impluseSource = null;
            _ownsVirtualCameraInstance = false;
        }

        private static CinemachineImpulseSource ResolveImpulseSource(CinemachineVirtualCameraBase virtualCamera)
        {
            if (virtualCamera == null)
            {
                return null;
            }

            return virtualCamera.GetComponent<CinemachineImpulseSource>()
                ?? virtualCamera.GetComponentInParent<CinemachineImpulseSource>();
        }

        #region Regular Camera Control Implementation
        private bool _isRecenterActive;
        private float _recenterSmoothTime = 0.25f;
        private float _targetPitch = 12f;
        private ATEditor.CameraRecenterTarget _recenterTarget;
        private bool _disableInputDuringRecenter;
        private float _framingBiasAngle = -8.0f;
        private float _deadzoneAngle = 1.5f;
        private bool _allowSoftInputInterrupt = true;
        private float _recenterYawVelocity;
        private float _recenterPitchVelocity;
        private float _softInputBlendWeight = 1.0f;
        private float _framingHold;

        private bool _isLookAtActive;
        private Vector3 _lookAtOffset = new Vector3(0, 1.2f, 0);
        private float _lookAtSmoothSpeed = 8f;
        private bool _lookAtFallbackToCharacter = true;
        private Transform _cachedLookAtTransform;

        private float _originalFov = -1f;
        private float _originalDistance = -1f;
        private float _targetFov = -1f;
        private float _targetDistance = -1f;
        private float _fovBlendSpeed = 5f;
        private bool _isFovTransitionActive;
        private bool _restoringLens;

        private bool _hasCapturedDutch;
        private bool _overrideDutchActive;
        private float _originalDutch;
        private float _targetDutch;

        private bool _hasCapturedPitch;
        private bool _overridePitchActive;
        private float _originalPitch;
        private float _targetPitchOverride;

        private bool _hasCapturedYaw;
        private bool _overrideYawActive;
        private float _originalYaw;
        private float _targetYawOverride;

        private bool _hasCapturedFraming;
        private bool _overrideFramingActive;
        private Vector2 _originalScreenPos;
        private Vector2 _targetScreenPos;
        private Vector3 _originalTrackedOffset;
        private Vector3 _targetTrackedOffset;
        private Vector3 _originalDeadZone;

        private bool _hasCapturedDamping;
        private bool _overrideDampingActive;
        private Vector3 _originalDamping;
        private Vector3 _targetDamping;

        private bool _isCloseupInputLocked;
        private FullBodyCloseup.Subject _bodySubject;
        private FullBodyCloseup _bodyShot;
        private object _bodyOwner;

        private bool _isInputDisabled;
        private bool _isYawLocked;
        private bool _isPitchLocked;
        private string _cachedHorizontalAxisName = "Mouse X";
        private string _cachedVerticalAxisName = "Mouse Y";
        private float _lockedYawValue;
        private float _lockedPitchValue;

        private void ApplyAxisInputState()
        {
            if (_virtualCamera == null) return;

            bool shouldLockYaw = _isInputDisabled || _isYawLocked || _framingHold > 0f || _isCloseupInputLocked || _bodyOwner != null;
            bool shouldLockPitch = _isInputDisabled || _isPitchLocked || _framingHold > 0f || _isCloseupInputLocked || _bodyOwner != null;

            if (_virtualCamera is CinemachineVirtualCamera vcam)
            {
                var pov = vcam.GetCinemachineComponent<CinemachinePOV>();
                if (pov != null)
                {
                    if (!string.IsNullOrEmpty(pov.m_HorizontalAxis.m_InputAxisName))
                    {
                        _cachedHorizontalAxisName = pov.m_HorizontalAxis.m_InputAxisName;
                    }
                    if (!string.IsNullOrEmpty(pov.m_VerticalAxis.m_InputAxisName))
                    {
                        _cachedVerticalAxisName = pov.m_VerticalAxis.m_InputAxisName;
                    }

                    if (shouldLockYaw)
                    {
                        pov.m_HorizontalAxis.m_InputAxisName = string.Empty;
                        pov.m_HorizontalAxis.m_InputAxisValue = 0f;
                    }
                    else
                    {
                        pov.m_HorizontalAxis.m_InputAxisName = !string.IsNullOrEmpty(_cachedHorizontalAxisName) ? _cachedHorizontalAxisName : "Mouse X";
                    }

                    if (shouldLockPitch)
                    {
                        pov.m_VerticalAxis.m_InputAxisName = string.Empty;
                        pov.m_VerticalAxis.m_InputAxisValue = 0f;
                    }
                    else
                    {
                        pov.m_VerticalAxis.m_InputAxisName = !string.IsNullOrEmpty(_cachedVerticalAxisName) ? _cachedVerticalAxisName : "Mouse Y";
                    }
                }
            }
            else if (_virtualCamera is CinemachineFreeLook freeLook)
            {
                if (!string.IsNullOrEmpty(freeLook.m_XAxis.m_InputAxisName))
                {
                    _cachedHorizontalAxisName = freeLook.m_XAxis.m_InputAxisName;
                }
                if (!string.IsNullOrEmpty(freeLook.m_YAxis.m_InputAxisName))
                {
                    _cachedVerticalAxisName = freeLook.m_YAxis.m_InputAxisName;
                }

                if (shouldLockYaw)
                {
                    freeLook.m_XAxis.m_InputAxisName = string.Empty;
                    freeLook.m_XAxis.m_InputAxisValue = 0f;
                }
                else
                {
                    freeLook.m_XAxis.m_InputAxisName = !string.IsNullOrEmpty(_cachedHorizontalAxisName) ? _cachedHorizontalAxisName : "Mouse X";
                }

                if (shouldLockPitch)
                {
                    freeLook.m_YAxis.m_InputAxisName = string.Empty;
                    freeLook.m_YAxis.m_InputAxisValue = 0f;
                }
                else
                {
                    freeLook.m_YAxis.m_InputAxisName = !string.IsNullOrEmpty(_cachedVerticalAxisName) ? _cachedVerticalAxisName : "Mouse Y";
                }
            }

            var inputProvider = _virtualCamera.GetComponent<CinemachineInputProvider>();
            if (inputProvider != null)
            {
                inputProvider.enabled = !shouldLockYaw && !shouldLockPitch;
            }
        }

        public void LockRotation(bool lockYaw, bool lockPitch)
        {
            _isYawLocked = lockYaw;
            _isPitchLocked = lockPitch;

            // 记录当前的锁定值，防止轴向漂移
            if (_virtualCamera is CinemachineVirtualCamera vcam)
            {
                var pov = vcam.GetCinemachineComponent<CinemachinePOV>();
                if (pov != null)
                {
                    _lockedYawValue = pov.m_HorizontalAxis.Value;
                    _lockedPitchValue = pov.m_VerticalAxis.Value;
                }
            }
            else if (_virtualCamera is CinemachineFreeLook freeLook)
            {
                _lockedYawValue = freeLook.m_XAxis.Value;
                _lockedPitchValue = freeLook.m_YAxis.Value;
            }

            ApplyAxisInputState();
        }

        public void UnlockRotation()
        {
            _isYawLocked = false;
            _isPitchLocked = false;
            ApplyAxisInputState();
        }

        public void StartRecenter(
            ATEditor.CameraRecenterTarget target,
            float smoothTime,
            float targetPitch,
            bool disableInput,
            float framingBiasAngle = -8.0f,
            float deadzoneAngle = 1.5f,
            bool allowSoftInput = true, ATEditor.CombatCameraSide side = ATEditor.CombatCameraSide.Authored, float holdSeconds = 0f)
        {
            _recenterTarget = target;
            _recenterSmoothTime = Mathf.Max(0.05f, smoothTime);
            _targetPitch = targetPitch;
            _disableInputDuringRecenter = disableInput;
            bool framing = target == ATEditor.CameraRecenterTarget.CombatFraming;
            _framingBiasAngle = framing ? ChooseFramingSide(side, framingBiasAngle) : framingBiasAngle;
            _framingHold = framing ? Mathf.Max(0f, holdSeconds) : 0f;
            if (CanDriveLens) ApplyAxisInputState();
            _deadzoneAngle = Mathf.Max(0.01f, deadzoneAngle);
            _allowSoftInputInterrupt = allowSoftInput;
            _recenterYawVelocity = 0f;
            _recenterPitchVelocity = 0f;
            _softInputBlendWeight = 1.0f;
            _isRecenterActive = true;

            if (_disableInputDuringRecenter)
            {
                EnableInput(false);
            }
        }

        // 只在片段进入时比较两侧机位，后续目标移动不重新选边。
        private float ChooseFramingSide(ATEditor.CombatCameraSide side, float bias)
        {
            if (side == ATEditor.CombatCameraSide.Authored || bias == 0f) return bias;
            float angle = Mathf.Abs(bias);
            if (side == ATEditor.CombatCameraSide.Left) return angle;
            if (side == ATEditor.CombatCameraSide.Right) return -angle;
            var target = _entity?.TargetFinder?.GetEffectiveTarget();
            var root = GetBindingRoot();
            var camera = GameCameraManager.Instance.MainCamera;
            if (!target || !root || !camera) return -angle;
            var axis = Vector3.ProjectOnPlane(target.position - root.position, Vector3.up);
            if (axis.sqrMagnitude < .01f) return -angle;
            float heading = Quaternion.LookRotation(axis).eulerAngles.y;
            var pivot = GetFollowTarget().position;
            float distance = Mathf.Max(1f, Vector3.Distance(camera.transform.position, pivot));
            float pitch = _targetPitch == -999f ? camera.transform.eulerAngles.x : _targetPitch;
            int obstacles = LayerMask.GetMask("Ground", "Wall");
            float Score(float yaw)
            {
                var direction = Quaternion.Euler(pitch, yaw, 0f) * Vector3.forward;
                var eye = pivot - direction * distance;
                float score = Mathf.Abs(Mathf.DeltaAngle(camera.transform.eulerAngles.y, yaw));
                if (Physics.SphereCast(pivot, .15f, -direction, out _, distance, obstacles, QueryTriggerInteraction.Ignore))
                    score += 360f;
                var toTarget = target.position + Vector3.up - eye;
                if (Physics.Linecast(eye, eye + toTarget, obstacles, QueryTriggerInteraction.Ignore))
                    score += 240f;
                return score + Vector3.Angle(direction, toTarget);
            }
            return Score(heading + angle) + 5f < Score(heading - angle) ? angle : -angle;
        }

        private static float NormalizeAngle(float angle)
        {
            angle %= 360f;
            if (angle > 180f) angle -= 360f;
            if (angle < -180f) angle += 360f;
            return angle;
        }

        public void UpdateRecenter(float deltaTime)
        {
            if (!_isRecenterActive || _virtualCamera == null || deltaTime <= 0f || !CanDriveLens) return;

            Transform root = GetBindingRoot();
            if (root == null) return;

            // 4. 软输入融合与打断检测 (Soft Input Blending / Interruption)
            if (_framingHold > 0f)
            {
                _framingHold = Mathf.Max(0f, _framingHold - deltaTime);
                if (_framingHold <= 0f) ApplyAxisInputState();
            }
            else if (!_disableInputDuringRecenter && _allowSoftInputInterrupt)
            {
                float playerInputX = Mathf.Abs(UnityEngine.Input.GetAxis("Mouse X"));
                float playerInputY = Mathf.Abs(UnityEngine.Input.GetAxis("Mouse Y"));
                if (playerInputX > 0.05f || playerInputY > 0.05f)
                {
                    // 玩家主动控制视角，平滑衰减回正权重并优雅让权
                    _softInputBlendWeight -= deltaTime * 5.0f;
                    if (_softInputBlendWeight <= 0.05f)
                    {
                        StopRecenter(true);
                        return;
                    }
                }
                else
                {
                    _softInputBlendWeight = Mathf.MoveTowards(_softInputBlendWeight, 1.0f, deltaTime * 2.0f);
                }
            }

            deltaTime *= _softInputBlendWeight;
            // 1. 智能构图逻辑：计算目标水平偏航角 (Yaw)
            float targetYaw = 0f;

            switch (_recenterTarget)
            {
                case ATEditor.CameraRecenterTarget.CombatFraming:
                    // 智能战斗对峙构图：以角色与怪物的空间连线为中心，施加黄金分割侧向偏角
                    Transform framingCombatTarget = _entity?.TargetFinder?.GetEffectiveTarget();
                    if (framingCombatTarget != null)
                    {
                        Vector3 toEnemy = framingCombatTarget.position - root.position;
                        toEnemy.y = 0;
                        if (toEnemy.sqrMagnitude > 0.01f)
                        {
                            float baseAngle = Quaternion.LookRotation(toEnemy.normalized).eulerAngles.y;
                            targetYaw = NormalizeAngle(baseAngle + _framingBiasAngle);
                        }
                        else
                        {
                            targetYaw = NormalizeAngle(root.eulerAngles.y + _framingBiasAngle);
                        }
                    }
                    else
                    {
                        targetYaw = NormalizeAngle(root.eulerAngles.y);
                    }
                    break;

                case ATEditor.CameraRecenterTarget.CharacterBack:
                    // 角色背后主视角：相机朝向与角色朝向一致，即从角色背后向前看
                    targetYaw = NormalizeAngle(root.eulerAngles.y);
                    break;

                case ATEditor.CameraRecenterTarget.MovementDirection:
                    // 移动突进方向：以移动输入或位移方向为对齐基准
                    Vector3 moveWorldDir = Vector3.zero;
                    if (_entity != null && _entity.MovementComponent != null && _entity.InputProvider != null)
                    {
                        Vector2 moveInput = _entity.InputProvider.GetMovementDirection();
                        if (moveInput.sqrMagnitude > 0.01f)
                        {
                            moveWorldDir = _entity.MovementComponent.CalculateWorldDirection(moveInput);
                        }
                    }

                    if (moveWorldDir.sqrMagnitude > 0.01f)
                    {
                        targetYaw = NormalizeAngle(Quaternion.LookRotation(moveWorldDir.normalized).eulerAngles.y);
                    }
                    else
                    {
                        targetYaw = NormalizeAngle(root.eulerAngles.y);
                    }
                    break;

                case ATEditor.CameraRecenterTarget.TargetDirection:
                    // 直接正对目标：无侧向偏移的死锁正面视角
                    Transform directCombatTarget = _entity?.TargetFinder?.GetEffectiveTarget();
                    if (directCombatTarget != null)
                    {
                        Vector3 dir = directCombatTarget.position - root.position;
                        dir.y = 0;
                        if (dir.sqrMagnitude > 0.01f)
                        {
                            targetYaw = NormalizeAngle(Quaternion.LookRotation(dir.normalized).eulerAngles.y);
                        }
                        else
                        {
                            targetYaw = NormalizeAngle(root.eulerAngles.y);
                        }
                    }
                    else
                    {
                        targetYaw = NormalizeAngle(root.eulerAngles.y);
                    }
                    break;
            }

            // 2 & 3. 动力学模型与三轴协同（二阶临界阻尼 SmoothDampAngle / SmoothDamp）
            if (_virtualCamera is CinemachineVirtualCamera vcam)
            {
                var pov = vcam.GetCinemachineComponent<CinemachinePOV>();
                if (pov != null)
                {
                    float currentYaw = pov.m_HorizontalAxis.Value;
                    float diffYaw = Mathf.DeltaAngle(currentYaw, targetYaw);

                    // 死区控制
                    if (Mathf.Abs(diffYaw) > _deadzoneAngle)
                    {
                        float newYaw = Mathf.SmoothDampAngle(currentYaw, targetYaw, ref _recenterYawVelocity, _recenterSmoothTime, 720f, deltaTime);
                        pov.m_HorizontalAxis.Value = newYaw;
                    }
                    else
                    {
                        _recenterYawVelocity = Mathf.MoveTowards(_recenterYawVelocity, 0f, 360f * deltaTime);
                    }

                    // 垂直俯仰角协同
                    if (Mathf.Abs(_targetPitch - (-999f)) > 0.1f)
                    {
                        float currentPitch = pov.m_VerticalAxis.Value;
                        float diffPitch = _targetPitch - currentPitch;
                        if (Mathf.Abs(diffPitch) > (_deadzoneAngle * 0.7f))
                        {
                            float newPitch = Mathf.SmoothDamp(currentPitch, _targetPitch, ref _recenterPitchVelocity, _recenterSmoothTime, 360f, deltaTime);
                            pov.m_VerticalAxis.Value = newPitch;
                        }
                        else
                        {
                            _recenterPitchVelocity = Mathf.MoveTowards(_recenterPitchVelocity, 0f, 180f * deltaTime);
                        }
                    }
                }
            }
            else if (_virtualCamera is CinemachineFreeLook freeLook)
            {
                float currentYaw = freeLook.m_XAxis.Value;
                float diffYaw = Mathf.DeltaAngle(currentYaw, targetYaw);

                if (Mathf.Abs(diffYaw) > _deadzoneAngle)
                {
                    float newYaw = Mathf.SmoothDampAngle(currentYaw, targetYaw, ref _recenterYawVelocity, _recenterSmoothTime, 720f, deltaTime);
                    freeLook.m_XAxis.Value = newYaw;
                }
                else
                {
                    _recenterYawVelocity = Mathf.MoveTowards(_recenterYawVelocity, 0f, 360f * deltaTime);
                }

                if (Mathf.Abs(_targetPitch - (-999f)) > 0.1f)
                {
                    float normY = Mathf.Clamp01((_targetPitch + 40f) / 80f);
                    float currentY = freeLook.m_YAxis.Value;
                    float diffY = normY - currentY;
                    if (Mathf.Abs(diffY) > 0.005f)
                    {
                        float newY = Mathf.SmoothDamp(currentY, normY, ref _recenterPitchVelocity, _recenterSmoothTime, 5f, deltaTime);
                        freeLook.m_YAxis.Value = newY;
                    }
                    else
                    {
                        _recenterPitchVelocity = Mathf.MoveTowards(_recenterPitchVelocity, 0f, 2f * deltaTime);
                    }
                }
            }
        }

        public void StopRecenter(bool restoreInput)
        {
            _isRecenterActive = false;
            _recenterYawVelocity = 0f;
            _recenterPitchVelocity = 0f;
            _softInputBlendWeight = 1.0f;

            bool held = _framingHold > 0f;
            _framingHold = 0f;
            if (!CanDriveLens) return;
            if (held) ApplyAxisInputState();
            if (restoreInput || _disableInputDuringRecenter)
            {
                EnableInput(true);
            }
        }

        public void StartLookAtTarget(Vector3 offset, float smoothSpeed, bool fallbackToCharacter)
        {
            _lookAtOffset = offset;
            _lookAtSmoothSpeed = Mathf.Max(0.1f, smoothSpeed);
            _lookAtFallbackToCharacter = fallbackToCharacter;
            _isLookAtActive = true;
            _cachedLookAtTransform = _virtualCamera != null ? _virtualCamera.LookAt : null;
        }

        public void UpdateLookAtTarget(float deltaTime)
        {
            if (!_isLookAtActive || _virtualCamera == null) return;

            Transform target = _entity?.TargetFinder?.GetEffectiveTarget();
            if (target != null)
            {
                Vector3 targetLookPos = target.position + _lookAtOffset;
                Transform root = GetBindingRoot();
                if (root != null)
                {
                    Vector3 dir = targetLookPos - _virtualCamera.transform.position;
                    if (dir.sqrMagnitude > 0.01f)
                    {
                        Quaternion targetRot = Quaternion.LookRotation(dir.normalized);
                        float targetYaw = NormalizeAngle(targetRot.eulerAngles.y);
                        float targetPitch = NormalizeAngle(targetRot.eulerAngles.x);

                        if (_virtualCamera is CinemachineVirtualCamera vcam)
                        {
                            var pov = vcam.GetCinemachineComponent<CinemachinePOV>();
                            if (pov != null)
                            {
                                float curYaw = pov.m_HorizontalAxis.Value;
                                float diffYaw = Mathf.DeltaAngle(curYaw, targetYaw);
                                float stepYaw = Mathf.Max(Mathf.Abs(diffYaw) * (1f - Mathf.Exp(-_lookAtSmoothSpeed * deltaTime)), _lookAtSmoothSpeed * 30f * deltaTime);
                                pov.m_HorizontalAxis.Value = Mathf.MoveTowardsAngle(curYaw, targetYaw, stepYaw);

                                float curPitch = pov.m_VerticalAxis.Value;
                                float diffPitch = targetPitch - curPitch;
                                float stepPitch = Mathf.Max(Mathf.Abs(diffPitch) * (1f - Mathf.Exp(-_lookAtSmoothSpeed * deltaTime)), _lookAtSmoothSpeed * 20f * deltaTime);
                                pov.m_VerticalAxis.Value = Mathf.MoveTowards(curPitch, targetPitch, stepPitch);
                            }
                        }
                    }
                }
            }
            else if (_lookAtFallbackToCharacter)
            {
                UpdateRecenter(deltaTime);
            }
        }

        public void StopLookAtTarget(bool restore)
        {
            _isLookAtActive = false;
            if (restore && _virtualCamera != null && _cachedLookAtTransform != null)
            {
                _virtualCamera.LookAt = _cachedLookAtTransform;
            }
        }

        // 每个队员持有同一台战斗虚拟相机。后台动作不能覆盖前台镜头。
        internal void PlayFeedback(CombatFeedbackProfile profile)
        {
            if (!CanDriveLens || !_virtualCamera || _bodyOwner != null || BattleCinematic.OwnsViewport) return;
            if (!_virtualCamera.TryGetComponent<CombatFeedbackLens>(out var lens))
                lens = _virtualCamera.gameObject.AddComponent<CombatFeedbackLens>();
            lens.Play(profile, _entity, MainCamTransform);
        }

        private bool CanDriveLens => _entity == null || _entity == TeamManager.Instance.LocalCharacter;

        public void SetCameraFOVAndDistance(float targetFOV, float targetDistance, float speed, bool instant = false)
        {
            if (_virtualCamera == null || !CanDriveLens) return;

            CaptureLensBaseline();

            _targetFov = targetFOV;
            _targetDistance = targetDistance;
            _fovBlendSpeed = Mathf.Max(0.1f, speed);
            _isFovTransitionActive = true;

            _restoringLens = false;
            if (instant)
            {
                ApplyLens(1f);
                _virtualCamera.PreviousStateIsValid = false;
            }
        }

        // 选人窗口与时间轴各自持有请求。旧窗口晚到的关闭通知不能取消切入角色的镜头。
        internal bool CutToBody(object owner, float pitch, float fov, float coverage, float returnSeconds)
        {
            if (!_virtualCamera || !CanDriveLens) return false;
            Transform root = _entity ? _entity.transform : transform;
            if (_bodySubject == null || _bodySubject.Root != root)
                _bodySubject = new FullBodyCloseup.Subject(root);
            _bodyShot = _virtualCamera.GetComponent<FullBodyCloseup>();
            if (!_bodyShot) _bodyShot = _virtualCamera.gameObject.AddComponent<FullBodyCloseup>();
            CombatFeedbackLens.Cancel();
            _bodyOwner = owner;
            var output = MainCamTransform;
            float yaw = output ? output.eulerAngles.y : _virtualCamera.State.FinalOrientation.eulerAngles.y;
            _bodyShot.Cut(owner, _bodySubject, yaw, pitch, fov, coverage, returnSeconds);
            ApplyAxisInputState();
            return true;
        }

        internal void EndBodyShot(object owner, bool immediate = false)
        {
            if (_bodyOwner == null || _bodyOwner != owner) return;
            if (_bodyShot) _bodyShot.Release(owner, immediate);
            _bodyOwner = null;
            if (CanDriveLens) ApplyAxisInputState();
        }

        public void SetCameraCloseup(ATEditor.CameraCloseupParams settings)
        {
            if (_virtualCamera == null || !CanDriveLens) return;

            if (settings.FullBody)
            {
                CutToBody(this, settings.CloseupPitch, settings.TargetFOV, settings.BodyCoverage, settings.ReturnSeconds);
                return;
            }
            CaptureLensBaseline();
            CaptureCloseupOverrides(settings);

            _targetFov = settings.TargetFOV;
            _targetDistance = settings.TargetDistance;

            _overrideDutchActive = settings.OverrideDutch;
            if (settings.OverrideDutch)
            {
                _targetDutch = Mathf.Clamp(settings.CloseupDutch, -45f, 45f);
            }
            else if (_hasCapturedDutch)
            {
                _targetDutch = _originalDutch;
            }

            _overridePitchActive = settings.OverridePitch;
            if (settings.OverridePitch)
            {
                _targetPitchOverride = ClampCameraPitch(settings.CloseupPitch);
            }
            else if (_hasCapturedPitch)
            {
                _targetPitchOverride = _originalPitch;
            }

            _overrideYawActive = settings.OverrideYawOffset;
            if (settings.OverrideYawOffset)
            {
                _targetYawOverride = NormalizeAngle(_originalYaw + settings.CloseupYawOffset);
            }
            else if (_hasCapturedYaw)
            {
                _targetYawOverride = _originalYaw;
            }

            _overrideFramingActive = settings.OverrideScreenFraming;
            if (settings.OverrideScreenFraming)
            {
                _targetScreenPos = new Vector2(
                    Mathf.Clamp01(settings.CloseupScreenPosition.x),
                    Mathf.Clamp01(settings.CloseupScreenPosition.y));
                _targetTrackedOffset = settings.CloseupTrackedOffset;
            }
            else if (_hasCapturedFraming)
            {
                _targetScreenPos = _originalScreenPos;
                _targetTrackedOffset = _originalTrackedOffset;
            }

            _overrideDampingActive = settings.OverrideScreenFraming && settings.OverrideFollowDamping;
            if (_overrideDampingActive)
            {
                _targetDamping = new Vector3(
                    Mathf.Max(0f, settings.CloseupFollowDamping.x),
                    Mathf.Max(0f, settings.CloseupFollowDamping.y),
                    Mathf.Max(0f, settings.CloseupFollowDamping.z));
            }
            else if (_hasCapturedDamping)
            {
                _targetDamping = _originalDamping;
            }

            if (_isCloseupInputLocked != settings.LockRotationInput)
            {
                _isCloseupInputLocked = settings.LockRotationInput;
                ApplyAxisInputState();
            }

            _fovBlendSpeed = Mathf.Max(0.1f, settings.BlendInSpeed);
            _isFovTransitionActive = true;
            _restoringLens = false;

            if (settings.InstantOnEnter)
            {
                ApplyLens(1f);
                // 跳过 FramingTransposer 的历史帧插值，确保距离、俯仰与屏幕居中在首帧瞬间到位
                _virtualCamera.PreviousStateIsValid = false;
            }
        }

        private void CaptureLensBaseline()
        {
            if (_originalFov >= 0f) return;

            if (_virtualCamera is CinemachineVirtualCamera vcam)
            {
                _originalFov = vcam.m_Lens.FieldOfView;
                var transposer = vcam.GetCinemachineComponent<CinemachineFramingTransposer>();
                if (transposer != null) _originalDistance = transposer.m_CameraDistance;
            }
            else if (_virtualCamera is CinemachineFreeLook freeLook)
            {
                _originalFov = freeLook.m_Lens.FieldOfView;
            }
        }

        private void CaptureCloseupOverrides(ATEditor.CameraCloseupParams settings)
        {
            if (_virtualCamera is CinemachineVirtualCamera vcam)
            {
                if (settings.OverrideDutch && !_hasCapturedDutch)
                {
                    _originalDutch = vcam.m_Lens.Dutch;
                    _hasCapturedDutch = true;
                }

                var pov = vcam.GetCinemachineComponent<CinemachinePOV>();
                if (pov != null)
                {
                    if (settings.OverridePitch && !_hasCapturedPitch)
                    {
                        _originalPitch = pov.m_VerticalAxis.Value;
                        _hasCapturedPitch = true;
                    }
                    if (settings.OverrideYawOffset && !_hasCapturedYaw)
                    {
                        _originalYaw = pov.m_HorizontalAxis.Value;
                        _hasCapturedYaw = true;
                    }
                }

                var body = vcam.GetCinemachineComponent<CinemachineFramingTransposer>();
                if (body != null)
                {
                    if (settings.OverrideScreenFraming && !_hasCapturedFraming)
                    {
                        _originalScreenPos = new Vector2(body.m_ScreenX, body.m_ScreenY);
                        _originalTrackedOffset = body.m_TrackedObjectOffset;
                        _originalDeadZone = new Vector3(body.m_DeadZoneWidth, body.m_DeadZoneHeight, body.m_DeadZoneDepth);
                        _hasCapturedFraming = true;
                    }
                    if (settings.OverrideScreenFraming && settings.OverrideFollowDamping && !_hasCapturedDamping)
                    {
                        _originalDamping = new Vector3(body.m_XDamping, body.m_YDamping, body.m_ZDamping);
                        _hasCapturedDamping = true;
                    }
                }
            }
            else if (_virtualCamera is CinemachineFreeLook freeLook)
            {
                if (settings.OverrideDutch && !_hasCapturedDutch)
                {
                    _originalDutch = freeLook.m_Lens.Dutch;
                    _hasCapturedDutch = true;
                }
                if (settings.OverridePitch && !_hasCapturedPitch)
                {
                    _originalPitch = freeLook.m_YAxis.Value * 80f - 40f;
                    _hasCapturedPitch = true;
                }
                if (settings.OverrideYawOffset && !_hasCapturedYaw)
                {
                    _originalYaw = freeLook.m_XAxis.Value;
                    _hasCapturedYaw = true;
                }
            }
        }

        private float ClampCameraPitch(float pitch)
        {
            if (_virtualCamera is CinemachineVirtualCamera vcam)
            {
                var pov = vcam.GetCinemachineComponent<CinemachinePOV>();
                if (pov != null)
                {
                    return Mathf.Clamp(pitch, pov.m_VerticalAxis.m_MinValue, pov.m_VerticalAxis.m_MaxValue);
                }
            }
            return Mathf.Clamp(pitch, -70f, 70f);
        }

        private bool ApplyLens(float weight)
        {
            weight = Mathf.Clamp01(weight);
            bool settled = true;

            float BlendPositive(float current, float target)
            {
                if (target <= 0f) return current;
                if (weight >= 1f || Mathf.Abs(current - target) < 0.001f) return target;
                float value = Mathf.Lerp(current, target, weight);
                if (Mathf.Abs(value - target) < 0.005f) return target;
                settled = false;
                return value;
            }

            float BlendValue(float current, float target, float epsilon = 0.005f)
            {
                if (weight >= 1f || Mathf.Abs(current - target) < epsilon) return target;
                float value = Mathf.Lerp(current, target, weight);
                if (Mathf.Abs(value - target) < epsilon) return target;
                settled = false;
                return value;
            }

            float BlendAngle(float current, float target)
            {
                float delta = Mathf.DeltaAngle(current, target);
                if (weight >= 1f || Mathf.Abs(delta) < 0.01f) return target;
                float next = NormalizeAngle(current + delta * weight);
                if (Mathf.Abs(Mathf.DeltaAngle(next, target)) < 0.01f) return target;
                settled = false;
                return next;
            }

            Vector3 BlendVector3(Vector3 current, Vector3 target, float epsilon = 0.002f)
            {
                if (weight >= 1f || (current - target).sqrMagnitude <= epsilon * epsilon) return target;
                Vector3 value = Vector3.Lerp(current, target, weight);
                if ((value - target).sqrMagnitude <= epsilon * epsilon) return target;
                settled = false;
                return value;
            }

            if (_virtualCamera is CinemachineVirtualCamera vcam)
            {
                vcam.m_Lens.FieldOfView = BlendPositive(vcam.m_Lens.FieldOfView, _targetFov);
                if (_overrideDutchActive || _hasCapturedDutch)
                {
                    vcam.m_Lens.Dutch = BlendValue(vcam.m_Lens.Dutch, _targetDutch, 0.01f);
                }

                var body = vcam.GetCinemachineComponent<CinemachineFramingTransposer>();
                if (body != null)
                {
                    body.m_CameraDistance = BlendPositive(body.m_CameraDistance, _targetDistance);

                    if (_overrideFramingActive || _hasCapturedFraming)
                    {
                        body.m_ScreenX = BlendValue(body.m_ScreenX, _targetScreenPos.x, 0.0005f);
                        body.m_ScreenY = BlendValue(body.m_ScreenY, _targetScreenPos.y, 0.0005f);
                        body.m_TrackedObjectOffset = BlendVector3(body.m_TrackedObjectOffset, _targetTrackedOffset);

                        if (!_restoringLens && _overrideFramingActive)
                        {
                            body.m_DeadZoneWidth = 0f;
                            body.m_DeadZoneHeight = 0f;
                            body.m_DeadZoneDepth = 0f;
                        }
                        else if (_hasCapturedFraming)
                        {
                            body.m_DeadZoneWidth = _originalDeadZone.x;
                            body.m_DeadZoneHeight = _originalDeadZone.y;
                            body.m_DeadZoneDepth = _originalDeadZone.z;
                        }
                    }

                    if (_overrideDampingActive || _hasCapturedDamping)
                    {
                        body.m_XDamping = BlendValue(body.m_XDamping, _targetDamping.x);
                        body.m_YDamping = BlendValue(body.m_YDamping, _targetDamping.y);
                        body.m_ZDamping = BlendValue(body.m_ZDamping, _targetDamping.z);
                    }
                }

                var pov = vcam.GetCinemachineComponent<CinemachinePOV>();
                if (pov != null)
                {
                    if (_overridePitchActive || _hasCapturedPitch)
                    {
                        float clampedTargetPitch = Mathf.Clamp(_targetPitchOverride, pov.m_VerticalAxis.m_MinValue, pov.m_VerticalAxis.m_MaxValue);
                        pov.m_VerticalAxis.Value = BlendValue(pov.m_VerticalAxis.Value, clampedTargetPitch, 0.01f);
                        if (_isPitchLocked) _lockedPitchValue = pov.m_VerticalAxis.Value;
                    }
                    if (_overrideYawActive || _hasCapturedYaw)
                    {
                        pov.m_HorizontalAxis.Value = BlendAngle(pov.m_HorizontalAxis.Value, _targetYawOverride);
                        if (_isYawLocked) _lockedYawValue = pov.m_HorizontalAxis.Value;
                    }
                }
            }
            else if (_virtualCamera is CinemachineFreeLook freeLook)
            {
                freeLook.m_Lens.FieldOfView = BlendPositive(freeLook.m_Lens.FieldOfView, _targetFov);
                if (_overrideDutchActive || _hasCapturedDutch)
                {
                    freeLook.m_Lens.Dutch = BlendValue(freeLook.m_Lens.Dutch, _targetDutch, 0.01f);
                }
                if (_overridePitchActive || _hasCapturedPitch)
                {
                    float normY = Mathf.Clamp01((_targetPitchOverride + 40f) / 80f);
                    freeLook.m_YAxis.Value = BlendValue(freeLook.m_YAxis.Value, normY, 0.001f);
                    if (_isPitchLocked) _lockedPitchValue = freeLook.m_YAxis.Value;
                }
                if (_overrideYawActive || _hasCapturedYaw)
                {
                    freeLook.m_XAxis.Value = BlendAngle(freeLook.m_XAxis.Value, _targetYawOverride);
                    if (_isYawLocked) _lockedYawValue = freeLook.m_XAxis.Value;
                }
            }

            return settled;
        }

        private void SetTargetsToCapturedBaseline()
        {
            _targetFov = _originalFov;
            _targetDistance = _originalDistance;
            if (_hasCapturedDutch) { _overrideDutchActive = true; _targetDutch = _originalDutch; }
            if (_hasCapturedPitch) { _overridePitchActive = true; _targetPitchOverride = _originalPitch; }
            if (_hasCapturedYaw) { _overrideYawActive = true; _targetYawOverride = _originalYaw; }
            if (_hasCapturedFraming) { _overrideFramingActive = true; _targetScreenPos = _originalScreenPos; _targetTrackedOffset = _originalTrackedOffset; }
            if (_hasCapturedDamping) { _overrideDampingActive = true; _targetDamping = _originalDamping; }
            _restoringLens = true;
        }

        // 换人时立即交回初始值，不能让旧角色继续在 LateUpdate 拉回镜头。
        private void ReleaseLens()
        {
            EndBodyShot(_bodyOwner, true);
            if (_isFovTransitionActive && _virtualCamera != null)
            {
                SetTargetsToCapturedBaseline();
                ApplyLens(1f);
            }
            ClearLensState();
        }

        private void ClearLensState()
        {
            _isFovTransitionActive = false;
            _restoringLens = false;
            _originalFov = -1f;
            _originalDistance = -1f;
            _hasCapturedDutch = false;
            _overrideDutchActive = false;
            _hasCapturedPitch = false;
            _overridePitchActive = false;
            _hasCapturedYaw = false;
            _overrideYawActive = false;
            _hasCapturedFraming = false;
            _overrideFramingActive = false;
            _hasCapturedDamping = false;
            _overrideDampingActive = false;

            if (_isCloseupInputLocked)
            {
                _isCloseupInputLocked = false;
                if (CanDriveLens) ApplyAxisInputState();
            }
        }

        public void ResetCameraFOVAndDistance(float speed)
        {
            ResetCameraCloseup(speed, true);
        }

        public void ResetCameraCloseup(float speed, bool restoreState = true)
        {
            if (_bodyOwner == (object)this)
            {
                EndBodyShot(this);
                return;
            }
            if (_isCloseupInputLocked)
            {
                _isCloseupInputLocked = false;
                if (CanDriveLens) ApplyAxisInputState();
            }

            if (!restoreState)
            {
                ClearLensState();
                return;
            }

            bool hasCapturedAny = _originalFov > 0f || _hasCapturedDutch || _hasCapturedPitch || _hasCapturedYaw || _hasCapturedFraming || _hasCapturedDamping;
            if (hasCapturedAny)
            {
                SetTargetsToCapturedBaseline();
                _fovBlendSpeed = Mathf.Max(0.1f, speed);
                _isFovTransitionActive = true;
            }
            else
            {
                _isFovTransitionActive = false;
            }
        }

        private void LateUpdate()
        {
            if (_virtualCamera == null || !Application.isPlaying) return;

            // 1. 如果处于轴向锁定状态且未被回正或注视驱动，则强制维持锁定角度
            if (!_isRecenterActive && !_isLookAtActive)
            {
                if (_virtualCamera is CinemachineVirtualCamera vcam)
                {
                    var pov = vcam.GetCinemachineComponent<CinemachinePOV>();
                    if (pov != null)
                    {
                        if (_isYawLocked && !_overrideYawActive) pov.m_HorizontalAxis.Value = _lockedYawValue;
                        if (_isPitchLocked && !_overridePitchActive) pov.m_VerticalAxis.Value = _lockedPitchValue;
                    }
                }
                else if (_virtualCamera is CinemachineFreeLook freeLook)
                {
                    if (_isYawLocked && !_overrideYawActive) freeLook.m_XAxis.Value = _lockedYawValue;
                    if (_isPitchLocked && !_overridePitchActive) freeLook.m_YAxis.Value = _lockedPitchValue;
                }
            }

            TickLensStep(Time.deltaTime);
        }

        private void TickLensStep(float deltaTime)
        {
            if (!_isFovTransitionActive || !CanDriveLens || deltaTime <= 0f) return;
            float weight = 1f - Mathf.Exp(-_fovBlendSpeed * deltaTime);
            bool settled = ApplyLens(weight);
            if (settled && _restoringLens) ReleaseLens();
        }
        #endregion

        #region CameraTargetAnchor Tracking
        private Vector3 _defaultFollowLocalPos;
        private Vector3 _defaultLookAtLocalPos;
        private bool _hasRecordedDefaultFollowPos;
        private bool _hasRecordedDefaultLookAtPos;
        private Vector3 _followDampingVelocity;
        private Vector3 _lookAtDampingVelocity;

        public void SetCameraTargetAnchor(ATEditor.CameraTargetScope scope, Vector3 targetWorldPos, float weight, bool syncX, bool syncY, bool syncZ, Vector3 offset, ATEditor.CameraTargetSpace space, bool enableDamping, float smoothTime, float deltaTime)
        {
            Transform root = GetBindingRoot();
            Transform followTarget = GetFollowTarget();
            Transform lookAtTarget = GetLookAtTarget();

            // 1. 首次控制时记录默认本地坐标
            if (followTarget != null && !_hasRecordedDefaultFollowPos)
            {
                _defaultFollowLocalPos = followTarget.localPosition;
                _hasRecordedDefaultFollowPos = true;
            }
            if (lookAtTarget != null && !_hasRecordedDefaultLookAtPos)
            {
                _defaultLookAtLocalPos = lookAtTarget.localPosition;
                _hasRecordedDefaultLookAtPos = true;
            }

            // 2. 将目标世界坐标转换至基准坐标系下的相对位置
            Vector3 targetLocalPos;
            if (space == ATEditor.CameraTargetSpace.CharacterLocal && root != null)
            {
                targetLocalPos = root.InverseTransformPoint(targetWorldPos) + offset;
            }
            else
            {
                Vector3 rootWorldPos = root != null ? root.position : transform.position;
                targetLocalPos = (targetWorldPos - rootWorldPos) + offset;
            }

            float clampedWeight = Mathf.Clamp01(weight);

            // 3. 应用至 Follow 目标
            if ((scope == ATEditor.CameraTargetScope.Both || scope == ATEditor.CameraTargetScope.FollowOnly) && followTarget != null)
            {
                Vector3 basePos = _defaultFollowLocalPos;
                Vector3 filteredPos = new Vector3(
                    syncX ? targetLocalPos.x : basePos.x,
                    syncY ? targetLocalPos.y : basePos.y,
                    syncZ ? targetLocalPos.z : basePos.z
                );
                Vector3 blendedPos = Vector3.Lerp(basePos, filteredPos, clampedWeight);

                if (enableDamping && deltaTime > 0f)
                {
                    followTarget.localPosition = Vector3.SmoothDamp(followTarget.localPosition, blendedPos, ref _followDampingVelocity, Mathf.Max(0.001f, smoothTime), Mathf.Infinity, deltaTime);
                }
                else
                {
                    followTarget.localPosition = blendedPos;
                }
            }

            // 4. 应用至 LookAt 目标
            if ((scope == ATEditor.CameraTargetScope.Both || scope == ATEditor.CameraTargetScope.LookAtOnly) && lookAtTarget != null)
            {
                // 如果 Follow 和 LookAt 是同一个对象，且 scope == Both，则无需重复赋值
                if (lookAtTarget == followTarget && scope == ATEditor.CameraTargetScope.Both)
                {
                    return;
                }

                Vector3 basePos = _defaultLookAtLocalPos;
                Vector3 filteredPos = new Vector3(
                    syncX ? targetLocalPos.x : basePos.x,
                    syncY ? targetLocalPos.y : basePos.y,
                    syncZ ? targetLocalPos.z : basePos.z
                );
                Vector3 blendedPos = Vector3.Lerp(basePos, filteredPos, clampedWeight);

                if (enableDamping && deltaTime > 0f)
                {
                    lookAtTarget.localPosition = Vector3.SmoothDamp(lookAtTarget.localPosition, blendedPos, ref _lookAtDampingVelocity, Mathf.Max(0.001f, smoothTime), Mathf.Infinity, deltaTime);
                }
                else
                {
                    lookAtTarget.localPosition = blendedPos;
                }
            }
        }

        public void RestoreCameraTargetAnchor(ATEditor.CameraTargetScope scope, float duration)
        {
            Transform followTarget = GetFollowTarget();
            Transform lookAtTarget = GetLookAtTarget();

            if ((scope == ATEditor.CameraTargetScope.Both || scope == ATEditor.CameraTargetScope.FollowOnly) && followTarget != null && _hasRecordedDefaultFollowPos)
            {
                followTarget.localPosition = _defaultFollowLocalPos;
                _followDampingVelocity = Vector3.zero;
            }

            if ((scope == ATEditor.CameraTargetScope.Both || scope == ATEditor.CameraTargetScope.LookAtOnly) && lookAtTarget != null && _hasRecordedDefaultLookAtPos)
            {
                lookAtTarget.localPosition = _defaultLookAtLocalPos;
                _lookAtDampingVelocity = Vector3.zero;
            }
        }
        #endregion
    }
}
