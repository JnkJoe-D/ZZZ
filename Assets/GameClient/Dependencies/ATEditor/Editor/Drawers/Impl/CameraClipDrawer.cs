using UnityEditor;
using UnityEngine;
using ATEditor;

namespace ATEditor.Editor
{
    /// <summary>
    /// 镜头演出片段抽屉 (CameraAnimationClip)
    /// </summary>
    [CustomDrawer(typeof(CameraAnimationClip))]
    public class CameraAnimationClipDrawer : ClipDrawer
    {
        private static bool _showBase = true;
        private static bool _showCamera = true;

        public override void DrawInspector(ClipBase clip)
        {
            if (clip is not CameraAnimationClip shot) return;

            const string change = "修改镜头演出";
            if (UndoContext != null && UndoContext.Length > 0) Undo.RecordObjects(UndoContext, change);
            EditorGUI.BeginChangeCheck();
            DrawBaseClipCard(clip, ref _showBase);
            _showCamera = EditorGUILayout.Foldout(_showCamera, "镜头演出", true, EditorStyles.foldoutHeader);
            if (_showCamera)
            {
                using (new EditorGUILayout.VerticalScope("box"))
                {
                    var prefab = (GameObject)EditorGUILayout.ObjectField("演出预制体", shot.cameraPrefab, typeof(GameObject), false);
                    if (prefab != shot.cameraPrefab)
                    {
                        shot.cameraPrefab = prefab;
                        shot.cameraRef ??= new ActionAssetReference();
                        shot.cameraRef.Clear();
                        if (prefab != null)
                        {
                            shot.cameraRef.assetPath = AssetDatabase.GetAssetPath(prefab);
                            shot.cameraRef.guid = AssetDatabase.AssetPathToGUID(shot.cameraRef.assetPath);
                            shot.cameraRef.assetName = prefab.name;
                        }
                    }
                    DrawSource(shot);
                }
            }
            if (!EditorGUI.EndChangeCheck()) return;
            if (UndoContext != null)
                foreach (var obj in UndoContext) EditorUtility.SetDirty(obj);
            MarkTimelineDirty(change);
        }

        private static void DrawSource(CameraAnimationClip shot)
        {
            var prefab = shot.cameraPrefab;
            var source = prefab != null ? prefab.GetComponent<ICinematicSource>() : null;
            var error = TimelineAuthoring.CinematicError(shot);
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Warning);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(prefab == null))
                    if (GUILayout.Button("打开演出预制体")) AssetDatabase.OpenAsset(prefab);
                using (new EditorGUI.DisabledScope(source?.Timeline == null))
                    if (GUILayout.Button("打开 Timeline")) AssetDatabase.OpenAsset(source.Timeline);
            }
            using (new EditorGUI.DisabledScope(error != null || EditorApplication.isPlayingOrWillChangePlaymode))
                if (GUILayout.Button("预览镜头")) CameraAnimationPreviewWindow.Open(shot);
        }
    }

    /// <summary>
    /// 常规相机控制片段抽屉 (CameraControlClip)
    /// </summary>
    [CustomDrawer(typeof(CameraControlClip))]
    public class CameraControlClipDrawer : ClipDrawer
    {
        private static bool _showBase = true;
        private static bool _showModeParams = true;

        public override void DrawInspector(ClipBase clip)
        {
            var controlClip = clip as CameraControlClip;
            if (controlClip == null) return;

            EditorGUI.BeginChangeCheck();

            // 1. 基础信息卡片
            DrawBaseClipCard(clip, ref _showBase, "基础信息");

            // 2. 控制模式与单选配置卡片
            _showModeParams = EditorGUILayout.Foldout(_showModeParams, "相机控制配置", true, EditorStyles.foldoutHeader);
            if (_showModeParams)
            {
                EditorGUILayout.BeginVertical("box");

                // 单选模式选择器
                controlClip.controlMode = (CameraControlMode)EditorGUILayout.EnumPopup("控制模式", controlClip.controlMode);
                EditorGUILayout.Space(4);

                switch (controlClip.controlMode)
                {
                    case CameraControlMode.LockRotation:
                        EditorGUILayout.HelpBox("【锁定旋转】：在技能期间冻结相机的自由旋转输入，防止玩家滑动视角破坏演出或造成朝向偏离。", MessageType.Info);
                        controlClip.lockYaw = EditorGUILayout.Toggle("锁定水平偏航", controlClip.lockYaw);
                        controlClip.lockPitch = EditorGUILayout.Toggle("锁定垂直俯仰", controlClip.lockPitch);
                        controlClip.unlockOnExit = EditorGUILayout.Toggle("退出片段时自动解锁", controlClip.unlockOnExit);
                        break;

                    case CameraControlMode.Recenter:
                        EditorGUILayout.HelpBox("【相机平滑回正】：基于二阶临界阻尼（SmoothDamp）与绝区零智能构图算法，平滑旋转主相机视角。", MessageType.Info);
                        controlClip.recenterTarget = (CameraRecenterTarget)EditorGUILayout.EnumPopup("回正基准方向", controlClip.recenterTarget);
                        controlClip.smoothTime = EditorGUILayout.Slider("平滑阻尼时间", controlClip.smoothTime, 0.05f, 1.0f);
                        controlClip.targetPitch = EditorGUILayout.FloatField(new GUIContent("目标俯仰角", "目标俯仰角（度）。如设置为 -999 则保持当前相机的俯仰角不变。绝区零黄金视角推荐 10°~14°。"), controlClip.targetPitch);
                        
                        if (controlClip.recenterTarget == CameraRecenterTarget.CombatFraming)
                        {
                            controlClip.framingSide = (CombatCameraSide)EditorGUILayout.EnumPopup("对峙机位", controlClip.framingSide);
                            controlClip.framingHoldSeconds = EditorGUILayout.Slider("构图输入保护（秒）", controlClip.framingHoldSeconds, 0f, controlClip.Duration);
                            controlClip.framingBiasAngle = EditorGUILayout.Slider(new GUIContent("对峙构图偏角", "沿用偏角符号时负数为右侧机位，正数为左侧机位。选侧模式只读取绝对值，0 为居中。"), controlClip.framingBiasAngle, -90.0f, 90.0f);
                        }

                        controlClip.deadzoneAngle = EditorGUILayout.Slider(new GUIContent("角度死区", "偏差小于该死区时不触发微调，防止视觉抖动。推荐 1.5°。"), controlClip.deadzoneAngle, 0.1f, 5.0f);
                        controlClip.allowSoftInputInterrupt = EditorGUILayout.Toggle(new GUIContent("允许玩家软输入让权", "玩家在回正中滑动鼠标/摇杆时，自适应平滑让权给玩家，避免硬拔河。"), controlClip.allowSoftInputInterrupt);
                        controlClip.disableInputDuringRecenter = EditorGUILayout.Toggle(new GUIContent("回正期间强制禁用输入", "若勾选则完全锁死旋转输入直到回正结束。"), controlClip.disableInputDuringRecenter);
                        controlClip.unlockInputOnExit = EditorGUILayout.Toggle("退出片段时解锁输入", controlClip.unlockInputOnExit);

                        EditorGUILayout.Space(4);
                        controlClip.enableDistanceAndFovOverride = EditorGUILayout.Toggle(new GUIContent("启用伴随拉距/FOV", "勾选后在视角回正的同时调整相机距离与 FOV 特写，并在退出片段时平滑还原。"), controlClip.enableDistanceAndFovOverride);
                        if (controlClip.enableDistanceAndFovOverride)
                        {
                            EditorGUI.indentLevel++;
                            controlClip.instantDistanceOnEnter = EditorGUILayout.Toggle(new GUIContent("进入时瞬间拉近", "勾选后进入片段时瞬间将相机拉近至特写距离，提供强烈的拼刀打击冲击感。"), controlClip.instantDistanceOnEnter);
                            controlClip.recenterDistance = EditorGUILayout.FloatField(new GUIContent("特写相机距离", "目标相机距离（米）。招架特写推荐拉近至 1.6m ~ 2.0m。"), controlClip.recenterDistance);
                            controlClip.recenterFOV = EditorGUILayout.Slider(new GUIContent("特写 FOV", "特写视野 FOV（度）。默认 45°。"), controlClip.recenterFOV, 20.0f, 100.0f);
                            controlClip.recenterFovBlendSpeed = EditorGUILayout.Slider(new GUIContent("过渡速度", "拉近/拉远过渡速度（未勾选瞬间拉近时生效）。"), controlClip.recenterFovBlendSpeed, 0.5f, 20.0f);
                            controlClip.recenterRestoreFovOnExit = EditorGUILayout.Toggle("退出片段时还原距离/FOV", controlClip.recenterRestoreFovOnExit);
                            if (controlClip.recenterRestoreFovOnExit)
                            {
                                controlClip.recenterRestoreSpeed = EditorGUILayout.Slider(new GUIContent("退出缓慢回调速度", "退出片段还原原始距离/FOV的平滑速度。推荐 1.5 ~ 2.5 缓慢平滑回调。"), controlClip.recenterRestoreSpeed, 0.5f, 10.0f);
                            }
                            EditorGUI.indentLevel--;
                        }
                        break;

                    case CameraControlMode.LookAtTarget:
                        EditorGUILayout.HelpBox("【注视目标】：将相机视角平滑对齐并注视当前战斗锁定目标。", MessageType.Info);
                        controlClip.lookAtOffset = EditorGUILayout.Vector3Field("注视点局部偏移", controlClip.lookAtOffset);
                        controlClip.trackSmoothSpeed = EditorGUILayout.Slider("追踪平滑速度", controlClip.trackSmoothSpeed, 1.0f, 25.0f);
                        controlClip.fallbackToCharacter = EditorGUILayout.Toggle("无目标时回正角色", controlClip.fallbackToCharacter);
                        controlClip.restoreLookAtOnExit = EditorGUILayout.Toggle("退出时恢复注视", controlClip.restoreLookAtOnExit);
                        break;

                    case CameraControlMode.FovTransition:
                        controlClip.fullBody = EditorGUILayout.Toggle("全身居中特写", controlClip.fullBody);
                        if (controlClip.fullBody)
                        {
                            EditorGUILayout.HelpBox("瞬切到当前角色，沿用镜头水平方向。按骨骼自动计算距离，片段结束或被打断时回拉。负俯仰角为仰视。", MessageType.Info);
                            controlClip.targetFOV = EditorGUILayout.Slider("垂直 FOV", controlClip.targetFOV, 25f, 80f);
                            controlClip.closeupPitch = EditorGUILayout.Slider("俯仰角", controlClip.closeupPitch, -35f, 35f);
                            controlClip.bodyCoverage = EditorGUILayout.Slider("全身占画幅比例", controlClip.bodyCoverage, .45f, .9f);
                            controlClip.returnSeconds = EditorGUILayout.Slider("回拉秒数", controlClip.returnSeconds, .05f, .6f);
                            break;
                        }
                        EditorGUILayout.HelpBox("【镜头特写与变焦】：动态或瞬间拉近 FOV、相机距离、俯仰角与屏幕构图。若需“瞬间拉近 + LookAt 居中 + 快速回归”，可勾选「进入时瞬间切换」与「覆盖屏幕构图 (LookAt 居中)」，并提高退出还原速度。", MessageType.Info);
                        controlClip.targetFOV = EditorGUILayout.Slider(new GUIContent("目标 FOV", "特写视野 FOV（度）。<= 0 时保持当前 FOV 不变。"), controlClip.targetFOV, 0.0f, 100.0f);
                        controlClip.targetDistance = EditorGUILayout.FloatField(new GUIContent("目标相机距离", "特写相机距离（米）。<= 0 时保持当前距离不变。"), controlClip.targetDistance);
                        controlClip.instantOnEnter = EditorGUILayout.Toggle(new GUIContent("进入时瞬间切换", "勾选后进入片段时瞬间完成拉近、俯仰角与构图居中切换，忽略进入过渡速度；退出时仍按退出还原速度回归正常。"), controlClip.instantOnEnter);
                        using (new EditorGUI.DisabledScope(controlClip.instantOnEnter))
                        {
                            controlClip.blendInSpeed = EditorGUILayout.Slider("进入过渡速度", controlClip.blendInSpeed, 0.5f, 50.0f);
                        }
                        controlClip.restoreOnExit = EditorGUILayout.Toggle("退出时还原初始状态", controlClip.restoreOnExit);
                        if (controlClip.restoreOnExit)
                        {
                            controlClip.blendOutSpeed = EditorGUILayout.Slider(new GUIContent("退出还原速度", "退出或打断后恢复初始状态的平滑速度，调大（如 15~30）可快速回归正常。"), controlClip.blendOutSpeed, 0.5f, 50.0f);
                        }

                        EditorGUILayout.Space(4);
                        controlClip.overridePitch = EditorGUILayout.Toggle(new GUIContent("覆盖俯仰角", "启用后在特写期间调整垂直俯仰角，并在退出还原时回归进入前角度。"), controlClip.overridePitch);
                        if (controlClip.overridePitch)
                        {
                            EditorGUI.indentLevel++;
                            controlClip.closeupPitch = EditorGUILayout.Slider(new GUIContent("目标俯仰角", "垂直俯仰角（度），正值为俯视，负值为仰视，0 为平视。"), controlClip.closeupPitch, -70.0f, 70.0f);
                            EditorGUI.indentLevel--;
                        }

                        controlClip.overrideYawOffset = EditorGUILayout.Toggle(new GUIContent("覆盖水平偏航偏移", "启用后在当前相机朝向基础上叠加水平偏航角偏移（度）。"), controlClip.overrideYawOffset);
                        if (controlClip.overrideYawOffset)
                        {
                            EditorGUI.indentLevel++;
                            controlClip.closeupYawOffset = EditorGUILayout.Slider(new GUIContent("水平偏航角偏移", "相对进入时相机的水平偏航角增量（度）。"), controlClip.closeupYawOffset, -180.0f, 180.0f);
                            EditorGUI.indentLevel--;
                        }

                        controlClip.overrideDutch = EditorGUILayout.Toggle(new GUIContent("覆盖镜头滚转角 (Dutch)", "启用后调整镜头倾斜滚转角（度）。"), controlClip.overrideDutch);
                        if (controlClip.overrideDutch)
                        {
                            EditorGUI.indentLevel++;
                            controlClip.closeupDutch = EditorGUILayout.Slider(new GUIContent("目标滚转角", "镜头倾斜滚转角（度）。"), controlClip.closeupDutch, -45.0f, 45.0f);
                            EditorGUI.indentLevel--;
                        }

                        EditorGUILayout.Space(4);
                        controlClip.overrideScreenFraming = EditorGUILayout.Toggle(new GUIContent("覆盖屏幕构图 (LookAt 居中)", "控制 FramingTransposer 的屏幕目标位置、偏移与阻尼，确保角色/LookAt 点精准处于屏幕中央。"), controlClip.overrideScreenFraming);
                        if (controlClip.overrideScreenFraming)
                        {
                            EditorGUI.indentLevel++;
                            float screenX = EditorGUILayout.Slider(new GUIContent("屏幕目标 X", "0.5 表示水平正中央。"), controlClip.closeupScreenPosition.x, 0.0f, 1.0f);
                            float screenY = EditorGUILayout.Slider(new GUIContent("屏幕目标 Y", "0.5 表示垂直正中央。"), controlClip.closeupScreenPosition.y, 0.0f, 1.0f);
                            controlClip.closeupScreenPosition = new Vector2(screenX, screenY);
                            controlClip.closeupTrackedOffset = EditorGUILayout.Vector3Field(new GUIContent("注视点局部偏移", "在 Follow/LookAt 锚点基础上叠加的局部偏移，(0,0,0) 直接居中锚点。"), controlClip.closeupTrackedOffset);
                            controlClip.overrideFollowDamping = EditorGUILayout.Toggle(new GUIContent("覆盖跟随阻尼", "特写期间覆盖 FramingTransposer 三轴阻尼，消除角色位移或瞬切带来的拖尾滞后。"), controlClip.overrideFollowDamping);
                            if (controlClip.overrideFollowDamping)
                            {
                                Vector3 damping = EditorGUILayout.Vector3Field(new GUIContent("特写跟随阻尼 (X/Y/Z)", "设为 (0,0,0) 可将 LookAt 点严格锁定在屏幕目标位置。"), controlClip.closeupFollowDamping);
                                controlClip.closeupFollowDamping = new Vector3(Mathf.Max(0f, damping.x), Mathf.Max(0f, damping.y), Mathf.Max(0f, damping.z));
                            }
                            EditorGUI.indentLevel--;
                        }

                        EditorGUILayout.Space(4);
                        controlClip.lockRotationInput = EditorGUILayout.Toggle(new GUIContent("特写期间锁定视角输入", "勾选后在特写片段期间锁定鼠标/摇杆旋转输入，防止玩家输入破坏特写角度，退出时自动解锁。"), controlClip.lockRotationInput);
                        break;
                }

                EditorGUILayout.EndVertical();
            }

            if (EditorGUI.EndChangeCheck())
            {
                if (UndoContext != null && UndoContext.Length > 0)
                {
                    Undo.RecordObjects(UndoContext, "Modify Camera Control Clip");
                    foreach (var ctx in UndoContext) EditorUtility.SetDirty(ctx);
                }
                MarkTimelineDirty("Modify Camera Control Clip");
            }
        }
    }

    /// <summary>
    /// 震屏脉冲片段抽屉 (CameraImpluseClip)
    /// </summary>
    [CustomDrawer(typeof(CameraImpluseClip))]
    public class CameraImpulseClipDrawer : ClipDrawer
    {
        private static bool _showBase = true;
        private static bool _showImpulse = true;

        public override void DrawInspector(ClipBase clip)
        {
            var impulseClip = clip as CameraImpluseClip;
            if (impulseClip == null) return;

            EditorGUI.BeginChangeCheck();

            // 1. 基础信息卡片
            DrawBaseClipCard(clip, ref _showBase, "基础信息");

            // 2. 脉冲参数卡片
            _showImpulse = EditorGUILayout.Foldout(_showImpulse, "震屏与冲力参数", true, EditorStyles.foldoutHeader);
            if (_showImpulse)
            {
                EditorGUILayout.BeginVertical("box");
                impulseClip.velocity = EditorGUILayout.Vector3Field("冲击方向速度", impulseClip.velocity);
                impulseClip.force = EditorGUILayout.FloatField("强度系数", impulseClip.force);
                EditorGUILayout.EndVertical();
            }

            if (EditorGUI.EndChangeCheck())
            {
                if (UndoContext != null && UndoContext.Length > 0)
                {
                    Undo.RecordObjects(UndoContext, "Modify Camera Impulse Clip");
                    foreach (var ctx in UndoContext) EditorUtility.SetDirty(ctx);
                }
                MarkTimelineDirty("Modify Camera Impulse Clip");
            }
        }
    }
}
