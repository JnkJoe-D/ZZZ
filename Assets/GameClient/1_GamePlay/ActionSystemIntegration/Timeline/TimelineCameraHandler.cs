// 复制来源：ATAdapters/Service/ATCameraHandler.cs；仅在本副本补齐生命周期接点。
using System;
using System.Collections.Generic;
using ATEditor;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Timeline
{
    /// <summary>
    /// Adapter used by skill runtime camera-related processes.
    /// </summary>
    public sealed class TimelineCameraHandler : ICameraHandler, IDisposable
    {
        private readonly RoleEntity _entity;
        private readonly HashSet<GameObject> _cameraInstances = new();
        private bool _disposed;
        public TimelineCameraHandler(RoleEntity entity)
        {
            _entity = entity;
        }

        
        public void GenerateImpulse()
        {
            _entity?.CameraController?.GenerateImpulse();
        }

        public void GenerateImpulseWithVelocity(Vector3 velocity, float force, float duration)
        {
            _entity?.CameraController?.GenerateImpulseWithVelocity(velocity, force ,duration);
        }

        public GameObject CreateCamera(GameObject prefab)
        {
            if (_disposed) throw new ObjectDisposedException(nameof(TimelineCameraHandler));
            var instance = _entity?.CameraController?.CreateCamera(prefab);
            if (instance != null) _cameraInstances.Add(instance);
            return instance;
        }

        public void DestroyCamera(GameObject cameraInstance)
        {
            if (_cameraInstances.Remove(cameraInstance))
                _entity?.CameraController?.DestroyCamera(cameraInstance);
        }

        public void PlayCameraTimeline(GameObject cameraInstance, CameraControlParams paramsObj)
        {
            _entity?.CameraController?.PlayCameraTimeline(cameraInstance, paramsObj, OnReleased);
        }

        private void OnReleased(GameObject instance) => _cameraInstances.Remove(instance);

        public void LockCameraRotation(bool lockYaw, bool lockPitch)
        {
            _entity?.CameraController?.LockRotation(lockYaw, lockPitch);
        }

        public void UnlockCameraRotation()
        {
            _entity?.CameraController?.UnlockRotation();
        }

        public void StartRecenter(CameraRecenterTarget target, float smoothTime, float targetPitch, bool disableInput, float framingBiasAngle = -8.0f, float deadzoneAngle = 1.5f, bool allowSoftInput = true)
        {
            _entity?.CameraController?.StartRecenter(target, smoothTime, targetPitch, disableInput, framingBiasAngle, deadzoneAngle, allowSoftInput);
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
            var instances = new List<GameObject>(_cameraInstances);
            _cameraInstances.Clear();
            foreach (var instance in instances)
                _entity?.CameraController?.DestroyCamera(instance);
            // 不全局解锁／回正：这些退出行为仍服从片段自己的恢复配置。
        }
    }
}
