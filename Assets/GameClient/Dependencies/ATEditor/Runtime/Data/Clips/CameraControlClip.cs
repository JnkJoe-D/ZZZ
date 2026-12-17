using System;
using UnityEngine;

namespace ATEditor
{
    /// <summary>
    /// 相机常规控制模式枚举（单选）
    /// </summary>
    public enum CombatCameraSide
    {
        [InspectorName("沿用偏角符号")] Authored,
        [InspectorName("右侧机位")] Right,
        [InspectorName("左侧机位")] Left,
        [InspectorName("自动选侧")] Auto
    }

    public enum CameraControlMode
    {
        [InspectorName("锁定旋转")]
        LockRotation = 0,

        [InspectorName("相机回正")]
        Recenter = 1,

        [InspectorName("注视目标")]
        LookAtTarget = 2,

        [InspectorName("镜头特写与变焦")]
        FovTransition = 3
    }

    /// <summary>
    /// 相机回正基准方向预设
    /// </summary>
    public enum CameraRecenterTarget
    {
        [InspectorName("智能战斗对峙")]
        CombatFraming = 0,

        [InspectorName("角色背后主视角")]
        CharacterBack = 1,

        [InspectorName("移动突进方向")]
        MovementDirection = 2,

        [InspectorName("直接正对目标")]
        TargetDirection = 3
    }

    /// <summary>
    /// 镜头特写与变焦模式（FovTransition）传递给相机控制服务的参数集合
    /// </summary>
    public struct CameraCloseupParams
    {
        public bool FullBody;
        public float BodyCoverage;
        public float ReturnSeconds;
        public float TargetFOV;
        public float TargetDistance;
        public float BlendInSpeed;
        public bool InstantOnEnter;
        public bool OverridePitch;
        public float CloseupPitch;
        public bool OverrideYawOffset;
        public float CloseupYawOffset;
        public bool OverrideDutch;
        public float CloseupDutch;
        public bool OverrideScreenFraming;
        public Vector2 CloseupScreenPosition;
        public Vector3 CloseupTrackedOffset;
        public bool OverrideFollowDamping;
        public Vector3 CloseupFollowDamping;
        public bool LockRotationInput;
    }

    /// <summary>
    /// 常规相机控制片段：用于技能期间控制主虚拟相机的旋转锁定、视角平滑回正、注视目标以及镜头拉近/变焦
    /// </summary>
    [Serializable]
    [ClipDefinition(typeof(CameraTrack), "相机控制")]
    public class CameraControlClip : ClipBase
    {
        [Header("核心控制模式 (单选)")]
        [ActionProperty("控制模式")]
        public CameraControlMode controlMode = CameraControlMode.LockRotation;

        #region 1. 锁定旋转参数
        [Header("锁定旋转参数")]
        [ActionProperty("退出片段时自动解锁")]
        [ATShowIf("controlMode", CameraControlMode.LockRotation)]
        public bool unlockOnExit = true;

        [ActionProperty("锁定水平偏航")]
        [ATShowIf("controlMode", CameraControlMode.LockRotation)]
        public bool lockYaw = true;

        [ActionProperty("锁定垂直俯仰")]
        [ATShowIf("controlMode", CameraControlMode.LockRotation)]
        public bool lockPitch = true;
        #endregion

        #region 2. 视角回正参数
        [Header("视角回正参数")]
        [ActionProperty("回正基准方向")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        public CameraRecenterTarget recenterTarget = CameraRecenterTarget.CombatFraming;

        [ActionProperty("平滑阻尼时间 (秒)")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        [Tooltip("二阶临界阻尼时间，数值越小回正越快越紧凑，推荐 0.2~0.35s")]
        public float smoothTime = 0.25f;

        [ActionProperty("目标俯仰角")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        [Tooltip("目标俯仰角（度），绝区零推荐黄金俯角 10°~14°。如设置为 -999 则保持当前相机的俯仰角不变。")]
        public float targetPitch = 12.0f;

        [ActionProperty("对峙构图侧向偏角")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        [Tooltip("仅在 CombatFraming 模式下生效。负数使角色偏左下，正数偏右下，0为居中。推荐 -8°")]
        public float framingBiasAngle = -8.0f;

        [ActionProperty("对峙机位")]
        public CombatCameraSide framingSide;
        [ActionProperty("构图输入保护秒数"), Min(0f)]
        public float framingHoldSeconds;

        [ActionProperty("角度死区")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        [Tooltip("小于该角度偏差时不触发微调，消除视觉抖动。推荐 1.5°")]
        public float deadzoneAngle = 1.5f;

        [ActionProperty("允许玩家输入软打断/融合")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        public bool allowSoftInputInterrupt = true;

        [ActionProperty("回正期间禁用旋转输入")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        [Tooltip("若为 true 则完全禁用玩家输入；若为 false 配合软输入融合可在玩家滑动时自适应让权")]
        public bool disableInputDuringRecenter = false;

        [ActionProperty("退出片段时解锁输入")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        public bool unlockInputOnExit = true;

        [Header("回正伴随距离与变焦特写")]
        [ActionProperty("启用伴随拉距/FOV")]
        [ATShowIf("controlMode", CameraControlMode.Recenter)]
        public bool enableDistanceAndFovOverride = false;

        [ActionProperty("进入时距离瞬间拉近 (瞬切)")]
        [ATShowIf("enableDistanceAndFovOverride", true)]
        [Tooltip("勾选后进入片段时瞬间将相机拉近至特写距离，提供强烈的拼刀打击冲击感")]
        public bool instantDistanceOnEnter = true;

        [ActionProperty("特写相机距离")]
        [ATShowIf("enableDistanceAndFovOverride", true)]
        [Tooltip("<= 0 则保持当前距离，招架特写推荐拉近至 1.6f ~ 2.0f")]
        public float recenterDistance = 1.8f;

        [ActionProperty("特写 FOV")]
        [ATShowIf("enableDistanceAndFovOverride", true)]
        public float recenterFOV = 45.0f;

        [ActionProperty("拉近/拉远过渡速度")]
        [ATShowIf("enableDistanceAndFovOverride", true)]
        public float recenterFovBlendSpeed = 6.0f;

        [ActionProperty("退出片段时还原距离/FOV")]
        [ATShowIf("enableDistanceAndFovOverride", true)]
        public bool recenterRestoreFovOnExit = true;

        [ActionProperty("退出回调速度 (缓慢还原)")]
        [ATShowIf("enableDistanceAndFovOverride", true)]
        [Tooltip("片段结束恢复原始距离与FOV的平滑速度，推荐 1.5 ~ 2.5f 缓慢平滑回调")]
        public float recenterRestoreSpeed = 2.0f;
        #endregion

        #region 3. 注视目标参数 (LookAtTarget)
        [Header("注视目标参数")]
        [ActionProperty("注视点局部偏移")]
        [ATShowIf("controlMode", CameraControlMode.LookAtTarget)]
        public Vector3 lookAtOffset = new Vector3(0f, 1.2f, 0f);

        [ActionProperty("追踪平滑速度")]
        [ATShowIf("controlMode", CameraControlMode.LookAtTarget)]
        public float trackSmoothSpeed = 8.0f;

        [ActionProperty("无目标时回正角色")]
        [ATShowIf("controlMode", CameraControlMode.LookAtTarget)]
        public bool fallbackToCharacter = true;

        [ActionProperty("退出时恢复控制")]
        [ATShowIf("controlMode", CameraControlMode.LookAtTarget)]
        public bool restoreLookAtOnExit = true;
        #endregion

        #region 4. FOV/距离特写参数 (FovTransition)
        [Header("FOV 与距离特写参数")]
        [ActionProperty("全身居中特写")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        public bool fullBody;

        [ActionProperty("全身占画幅比例"), Range(.45f, .9f)]
        [ATShowIf("fullBody", true)]
        public float bodyCoverage = .78f;

        [ActionProperty("回拉秒数"), Range(.05f, .6f)]
        [ATShowIf("fullBody", true)]
        public float returnSeconds = .18f;

        [ActionProperty("目标 FOV")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        public float targetFOV = 45.0f;

        [ActionProperty("目标相机距离")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("若 <= 0 则保持当前距离不变")]
        public float targetDistance = 3.5f;

        [ActionProperty("进入时瞬间切换")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("勾选后进入片段时瞬间完成视野拉近、俯仰角与构图切换；退出时仍按退出还原速度回归正常")]
        public bool instantOnEnter = false;

        [ActionProperty("进入过渡速度")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        public float blendInSpeed = 5.0f;

        [ActionProperty("退出还原速度")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("片段退出或中断时回归初始状态的平滑速度，数值越大回归越快")]
        public float blendOutSpeed = 5.0f;

        [ActionProperty("退出时还原初始状态")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        public bool restoreOnExit = true;

        [Header("特写角度与构图覆盖")]
        [ActionProperty("覆盖俯仰角")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("启用后在特写期间调整垂直俯仰角，并在退出还原时回归进入前角度")]
        public bool overridePitch = false;

        [ActionProperty("目标俯仰角")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("特写目标垂直俯仰角（度），正值为俯视，负值为仰视，0 为平视（范围 -70°~70°）")]
        public float closeupPitch = 10.0f;

        [ActionProperty("覆盖水平偏航偏移")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("启用后相对进入特写时的水平视角施加偏航角偏移（度），退出还原时回归原视角")]
        public bool overrideYawOffset = false;

        [ActionProperty("水平偏航角偏移")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("相对进入时相机偏航角的增量（度，范围 -180°~180°）")]
        public float closeupYawOffset = 0.0f;

        [ActionProperty("覆盖镜头滚转角 (Dutch)")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        public bool overrideDutch = false;

        [ActionProperty("目标滚转角 (Dutch)")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        public float closeupDutch = 0.0f;

        [ActionProperty("覆盖屏幕构图 (LookAt 居中)")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("启用后直接控制 FramingTransposer 的屏幕目标位置与阻尼，确保角色/LookAt 点精准处于屏幕中央")]
        public bool overrideScreenFraming = false;

        [ActionProperty("屏幕目标位置 (X/Y)")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("(0.5, 0.5) 表示 LookAt 锚点处于屏幕正中央")]
        public Vector2 closeupScreenPosition = new Vector2(0.5f, 0.5f);

        [ActionProperty("注视点局部偏移")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("在 LookAt/Follow 锚点基础上叠加的局部偏移；(0,0,0) 即直接居中锚点")]
        public Vector3 closeupTrackedOffset = Vector3.zero;

        [ActionProperty("覆盖跟随阻尼")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("特写期间覆盖 FramingTransposer 的 X/Y/Z 阻尼，避免角色移动或瞬切时画面滞后")]
        public bool overrideFollowDamping = true;

        [ActionProperty("特写跟随阻尼 (X/Y/Z)")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("设为 (0,0,0) 可消除所有滞后，使 LookAt 点在特写期间严格锁定在屏幕目标位置")]
        public Vector3 closeupFollowDamping = Vector3.zero;

        [ActionProperty("特写期间锁定视角输入")]
        [ATShowIf("controlMode", CameraControlMode.FovTransition)]
        [Tooltip("勾选后在特写片段期间锁定玩家旋转输入，防止鼠标/摇杆破坏特写俯仰角或构图，退出时自动解锁")]
        public bool lockRotationInput = false;
        #endregion

        public CameraCloseupParams CreateCloseupParams()
        {
            return new CameraCloseupParams
            {
                FullBody = fullBody,
                BodyCoverage = bodyCoverage,
                ReturnSeconds = returnSeconds,
                TargetFOV = targetFOV,
                TargetDistance = targetDistance,
                BlendInSpeed = blendInSpeed,
                InstantOnEnter = instantOnEnter,
                OverridePitch = overridePitch,
                CloseupPitch = closeupPitch,
                OverrideYawOffset = overrideYawOffset,
                CloseupYawOffset = closeupYawOffset,
                OverrideDutch = overrideDutch,
                CloseupDutch = closeupDutch,
                OverrideScreenFraming = overrideScreenFraming,
                CloseupScreenPosition = closeupScreenPosition,
                CloseupTrackedOffset = closeupTrackedOffset,
                OverrideFollowDamping = overrideFollowDamping,
                CloseupFollowDamping = closeupFollowDamping,
                LockRotationInput = lockRotationInput
            };
        }

        public CameraControlClip()
        {
            clipName = "Camera Control Clip";
            duration = 0.5f;
        }

        public override ClipBase Clone()
        {
            return new CameraControlClip
            {
                clipId = Guid.NewGuid().ToString(),
                clipName = this.clipName,
                startTime = this.startTime,
                duration = this.duration,
                isEnabled = this.isEnabled,
                controlMode = this.controlMode,
                // 目标锁定模式
                unlockOnExit = this.unlockOnExit,
                lockYaw = this.lockYaw,
                lockPitch = this.lockPitch,
                // 镜头回正模式
                recenterTarget = this.recenterTarget,
                smoothTime = this.smoothTime,
                targetPitch = this.targetPitch,
                framingBiasAngle = this.framingBiasAngle,
                framingSide = this.framingSide,
                framingHoldSeconds = this.framingHoldSeconds,
                deadzoneAngle = this.deadzoneAngle,
                allowSoftInputInterrupt = this.allowSoftInputInterrupt,
                disableInputDuringRecenter = this.disableInputDuringRecenter,
                unlockInputOnExit = this.unlockInputOnExit,
                enableDistanceAndFovOverride = this.enableDistanceAndFovOverride,
                instantDistanceOnEnter = this.instantDistanceOnEnter,
                recenterDistance = this.recenterDistance,
                recenterFOV = this.recenterFOV,
                recenterFovBlendSpeed = this.recenterFovBlendSpeed,
                recenterRestoreFovOnExit = this.recenterRestoreFovOnExit,
                recenterRestoreSpeed = this.recenterRestoreSpeed,
                // 镜头朝向目标
                lookAtOffset = this.lookAtOffset,
                trackSmoothSpeed = this.trackSmoothSpeed,
                fallbackToCharacter = this.fallbackToCharacter,
                restoreLookAtOnExit = this.restoreLookAtOnExit,
                // 视场角 (FOV) 控制
                fullBody = this.fullBody,
                bodyCoverage = this.bodyCoverage,
                returnSeconds = this.returnSeconds,
                targetFOV = this.targetFOV,
                targetDistance = this.targetDistance,
                instantOnEnter = this.instantOnEnter,
                blendInSpeed = this.blendInSpeed,
                blendOutSpeed = this.blendOutSpeed,
                restoreOnExit = this.restoreOnExit,
                overridePitch = this.overridePitch,
                closeupPitch = this.closeupPitch,
                overrideYawOffset = this.overrideYawOffset,
                closeupYawOffset = this.closeupYawOffset,
                overrideDutch = this.overrideDutch,
                closeupDutch = this.closeupDutch,
                overrideScreenFraming = this.overrideScreenFraming,
                closeupScreenPosition = this.closeupScreenPosition,
                closeupTrackedOffset = this.closeupTrackedOffset,
                overrideFollowDamping = this.overrideFollowDamping,
                closeupFollowDamping = this.closeupFollowDamping,
                lockRotationInput = this.lockRotationInput
            };
        }
    }
}
