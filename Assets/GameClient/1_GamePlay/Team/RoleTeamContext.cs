using Cinemachine;
using Game.GamePlay;
using UnityEngine;

namespace Game.GamePlay
{
    public sealed class RoleTeamContext : MonoBehaviour
    {
        [SerializeField]
        private CinemachineVirtualCameraBase sharedVirtualCamera;
        private RoleEntity _activeRole;
        private TargetLocker _targetLocker;
        private RoleTargetFinder _targetFinder;

        public IInputProvider InputProvider => _activeRole?.InputProvider;
        public TargetLocker TargetLocker => _targetLocker;
        public ITargetFinder TargetFinder => _targetFinder;
        public CinemachineVirtualCameraBase SharedVirtualCamera => sharedVirtualCamera;
        public RoleEntity ActiveRole => _activeRole;

        public void Initialize(RoleTargetFinder.RoleTargetFinderCfg targetConfig = null, TargetLockerConfig lockerConfig = null)
        {
            ResolveSharedVirtualCamera();
            _targetLocker = new TargetLocker(lockerConfig);
            _targetFinder = new RoleTargetFinder(targetConfig, _targetLocker);
            if (_activeRole != null)
            {
                _targetLocker.Initialize(_activeRole);
                _targetFinder.Initialize(_activeRole);
            }
        }

        public void SetActiveRole(RoleEntity activeRole)
        {
            _activeRole = activeRole;
            _targetLocker?.Initialize(activeRole);
            _targetFinder?.Initialize(activeRole);
            SyncTransformToActiveRole();
        }

        // 正式队伍由 TeamManager 驱动。独立宿主同样显式传入步长，空渲染帧不补逻辑帧。
        public void LogicTick(float logicDeltaTime)
        {
            _targetLocker?.LogicTick(logicDeltaTime);
            _targetFinder?.LogicTick(logicDeltaTime);
        }

        private void OnDestroy()
        {
            _targetLocker?.Dispose();
            _targetLocker = null;
            _targetFinder?.Dispose();
            _targetFinder = null;
        }

        private void LateUpdate()
        {
            SyncTransformToActiveRole();
        }




        private void ResolveSharedVirtualCamera()
        {
            if (sharedVirtualCamera == null)
            {
                sharedVirtualCamera = GetComponentInChildren<CinemachineVirtualCameraBase>(true);
            }
        }

        private void SyncTransformToActiveRole()
        {
            if (_activeRole == null)
            {
                return;
            }

            transform.SetPositionAndRotation(_activeRole.transform.position, _activeRole.transform.rotation);
        }
    }
}
