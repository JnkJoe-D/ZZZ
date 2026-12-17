using UnityEngine;

namespace ATEditor
{
    /// <summary>
    /// 技能运行时处理进程使用的相机服务接口。
    /// </summary>
    public interface ICameraHandler : IService
    {
        void GenerateImpulse();
        void GenerateImpulseWithVelocity(Vector3 velocity, float force, float duration);

        // 演出时间为片段内的局部时间。片段身份用于配对退出与中断。
        void SampleCinematic(CameraAnimationClip clip, float localTime);
        void StopCinematic(CameraAnimationClip clip);

        // 常规相机控制 (CameraControlClip)
        void LockCameraRotation(bool lockYaw, bool lockPitch);
        void UnlockCameraRotation();
        void StartRecenter(CameraRecenterTarget target, float smoothTime, float targetPitch, bool disableInput, float framingBiasAngle = -8.0f, float deadzoneAngle = 1.5f, bool allowSoftInput = true, ATEditor.CombatCameraSide side = ATEditor.CombatCameraSide.Authored, float holdSeconds = 0f);
        void UpdateRecenter(float deltaTime);
        void StopRecenter(bool restoreInput);
        void StartLookAtTarget(Vector3 offset, float smoothSpeed, bool fallbackToCharacter);
        void UpdateLookAtTarget(float deltaTime);
        void StopLookAtTarget(bool restore);
        void SetCameraFOVAndDistance(float targetFOV, float targetDistance, float speed, bool instant = false);
        void ResetCameraFOVAndDistance(float speed);
        void SetCameraCloseup(CameraCloseupParams settings);
        void ResetCameraCloseup(float speed, bool restoreState = true);

        // 目标跟随控制 (CameraTargetClip)
        void SetCameraTargetAnchor(CameraTargetScope scope, Vector3 targetWorldPos, float weight, bool syncX, bool syncY, bool syncZ, Vector3 offset, CameraTargetSpace space, bool enableDamping, float smoothTime, float deltaTime);
        void RestoreCameraTargetAnchor(CameraTargetScope scope, float duration);
    }
}
