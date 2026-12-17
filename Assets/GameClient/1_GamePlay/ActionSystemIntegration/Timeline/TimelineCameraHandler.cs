using System;
using ATEditor;
using Game.GamePlay.ActionSystemIntegration.Role;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>
    /// Adapter used by skill runtime camera-related processes.
    /// </summary>
    public sealed class TimelineCameraHandler : ICameraHandler, IDisposable
    {
        private readonly RoleEntity _entity;
        private CameraAnimationClip _clip;
        private float _localTime;
        private ICinematicPlayback _playback;
        private bool _allowed;
        private bool _attempted;
        private bool _disposed;

        public TimelineCameraHandler(RoleEntity entity)
        {
            _entity = entity;
            _allowed = !(entity is ActionRoleEntity role && role.RequiresCinematicConfirmation);
        }

        // 服务随本轮播放销毁。提前确认会等待片段，延迟确认只采样尚未结束的片段。
        internal void SetCinematicAllowed(bool allowed)
        {
            if (_disposed || _allowed == allowed) return;
            _allowed = allowed;
            if (!allowed) ClearCinematic();
            else if (_clip != null) Present();
        }

        public void SampleCinematic(CameraAnimationClip clip, float localTime)
        {
            if (_disposed || (_clip != null && _clip != clip)) return;
            _clip = clip;
            _localTime = localTime;
            if (_allowed) Present();
        }

        private void Present()
        {
            if (_entity == null || _entity != TeamManager.Instance.LocalCharacter)
            {
                SetCinematicAllowed(false);
                return;
            }

            if (!_attempted)
            {
                // 绑定失败保留战斗视角，避免同一片段每帧创建和报错。
                _attempted = true;
                _playback = _entity.CameraController?.PlayCinematic(_clip.cameraPrefab, _localTime);
            }
            else _playback?.Sample(_localTime);
        }

        public void StopCinematic(CameraAnimationClip clip)
        {
            if (_clip == clip) ClearCinematic();
        }

        private void ClearCinematic()
        {
            _clip = null;
            _attempted = false;
            _playback?.Release();
            _playback = null;
        }

        public void GenerateImpulse()
        {
            _entity?.CameraController?.GenerateImpulse();
        }

        public void GenerateImpulseWithVelocity(Vector3 velocity, float force, float duration)
        {
            _entity?.CameraController?.GenerateImpulseWithVelocity(velocity, force ,duration);
        }

        public void LockCameraRotation(bool lockYaw, bool lockPitch)
        {
            _entity?.CameraController?.LockRotation(lockYaw, lockPitch);
        }

        public void UnlockCameraRotation()
        {
            _entity?.CameraController?.UnlockRotation();
        }

        public void StartRecenter(CameraRecenterTarget target, float smoothTime, float targetPitch, bool disableInput, float framingBiasAngle = -8.0f, float deadzoneAngle = 1.5f, bool allowSoftInput = true, ATEditor.CombatCameraSide side = ATEditor.CombatCameraSide.Authored, float holdSeconds = 0f)
        {
            _entity?.CameraController?.StartRecenter(target, smoothTime, targetPitch, disableInput, framingBiasAngle, deadzoneAngle, allowSoftInput, side, holdSeconds);
        }

        public void UpdateRecenter(float deltaTime)
        {
            _entity?.CameraController?.UpdateRecenter(deltaTime);
        }

        public void StopRecenter(bool restoreInput)
        {
            _entity?.CameraController?.StopRecenter(restoreInput);
        }

        public void StartLookAtTarget(Vector3 offset, float smoothSpeed, bool fallbackToCharacter)
        {
            _entity?.CameraController?.StartLookAtTarget(offset, smoothSpeed, fallbackToCharacter);
        }

        public void UpdateLookAtTarget(float deltaTime)
        {
            _entity?.CameraController?.UpdateLookAtTarget(deltaTime);
        }

        public void StopLookAtTarget(bool restore)
        {
            _entity?.CameraController?.StopLookAtTarget(restore);
        }

        public void SetCameraFOVAndDistance(float targetFOV, float targetDistance, float speed, bool instant = false)
        {
            _entity?.CameraController?.SetCameraFOVAndDistance(targetFOV, targetDistance, speed, instant);
        }

        public void ResetCameraFOVAndDistance(float speed)
        {
            _entity?.CameraController?.ResetCameraFOVAndDistance(speed);
        }

        public void SetCameraCloseup(CameraCloseupParams settings)
        {
            _entity?.CameraController?.SetCameraCloseup(settings);
        }

        public void ResetCameraCloseup(float speed, bool restoreState = true)
        {
            _entity?.CameraController?.ResetCameraCloseup(speed, restoreState);
        }

        public void SetCameraTargetAnchor(CameraTargetScope scope, Vector3 targetWorldPos, float weight, bool syncX, bool syncY, bool syncZ, Vector3 offset, CameraTargetSpace space, bool enableDamping, float smoothTime, float deltaTime)
        {
            _entity?.CameraController?.SetCameraTargetAnchor(scope, targetWorldPos, weight, syncX, syncY, syncZ, offset, space, enableDamping, smoothTime, deltaTime);
        }

        public void RestoreCameraTargetAnchor(CameraTargetScope scope, float duration)
        {
            _entity?.CameraController?.RestoreCameraTargetAnchor(scope, duration);
        }

        public void Dispose()
        {
            if (_disposed) return;
            _disposed = true;
            ClearCinematic();
            // 不全局解锁／回正：这些退出行为仍服从片段自己的恢复配置。
        }
    }
}
