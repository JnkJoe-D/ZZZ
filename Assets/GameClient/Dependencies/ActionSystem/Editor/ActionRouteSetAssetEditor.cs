// 提炼来源：Assets/Editor/ActionConfig/ActionRouteSetAssetEditor.cs。保留原交互/配置语义，项目依赖通过通用契约替换。
using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>
    /// 通用路由集合资产自定义检视面板
    /// 从旧编辑器提炼：保留统计概览、批量折叠展开与健康体检。
    /// </summary>
    [CustomEditor(typeof(ActionRouteSetAsset))]
    public class ActionRouteSetAssetEditor : UnityEditor.Editor
    {
        // 序列化属性缓存
        private SerializedProperty _routesProp;

        // 折叠卡片状态缓存
        private bool _settingsExpanded = true;
        private bool _routesExpanded = true;
        private ActionWorkspaceNavigation _workspaceNavigation;

        private void OnEnable()
        {
            InputEditorContext.Changed += Repaint;
            _workspaceNavigation = new ActionWorkspaceNavigation();
            ActionEditorSources.InvalidateRouteWindows(target);
            _routesProp = serializedObject.FindProperty("Routes");
        }

        private void OnDisable()
        {
            InputEditorContext.Changed -= Repaint;
            ActionEditorSources.InvalidateRouteWindows(target);
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();

            ActionRouteSetAsset asset = (ActionRouteSetAsset)target;
            if (asset == null) return;

            // 统计关键指标
            GatherRouteStatistics(asset, out int totalRoutes, out int totalActions, out int validActions, out int totalEvents, out int immediateCount, out int deferredCount, out int inputTriggerCount, out int autoTriggerCount);

            // 顶部核心看板
            DrawHeroBanner(asset, totalRoutes, validActions, totalEvents);

            EditorGUILayout.Space(6f);

            // 快捷工具栏与体检
            DrawQuickActionsToolbar(asset);

            if (GUILayout.Button("路由优先级 · 统一管理"))
                RoutePriorityWindow.Open(asset);
            _workspaceNavigation.Draw(asset);
            InputEditorContext.DrawSelector(asset);

            EditorGUILayout.Space(8f);

            // 卡片一 领域与基础配置
            DrawSettingsCard(asset, immediateCount, deferredCount, inputTriggerCount, autoTriggerCount);

            EditorGUILayout.Space(6f);

            // 卡片二 路由大盘
            DrawRoutesCard(asset, totalRoutes, immediateCount, deferredCount);

            EditorGUILayout.Space(10f);

            serializedObject.ApplyModifiedProperties();
        }

        // 核心看板
        private void DrawHeroBanner(ActionRouteSetAsset asset, int totalRoutes, int validActions, int totalEvents)
        {



            Color bannerBg = EditorGUIUtility.isProSkin
                ? new Color(0.18f, 0.22f, 0.28f, 0.9f) : new Color(0.88f, 0.90f, 0.94f, 0.95f);

            Color accentBarColor = new Color(0.40f, 0.70f, 0.85f, 1f);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                Rect rect = EditorGUILayout.GetControlRect(false, 48f);
                EditorGUI.DrawRect(rect, bannerBg);
                EditorGUI.DrawRect(new Rect(rect.x, rect.y, 5f, rect.height), accentBarColor);

                string badge = "通用路由集";

                GUIStyle titleStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    fontSize = 14,
                    alignment = TextAnchor.MiddleLeft
                };
                if (EditorGUIUtility.isProSkin) titleStyle.normal.textColor = Color.white;

                GUIStyle subStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    alignment = TextAnchor.MiddleLeft
                };

                Rect titleRect = new Rect(rect.x + 12f, rect.y + 4f, rect.width - 20f, 20f);
                EditorGUI.LabelField(titleRect, $"{badge}  {asset.name}", titleStyle);

                string scopeDesc = "通用路由集";
                string routesDesc = $"路由总数: {totalRoutes} 条";
                string actionsDesc = $"动作目标: {validActions} 项";
                string eventsDesc = $"伴随事件: {totalEvents} 项";
                string metaLine = $"{scopeDesc}     {routesDesc}     {actionsDesc}     {eventsDesc}";

                Rect metaRect = new Rect(rect.x + 12f, rect.y + 26f, rect.width - 20f, 16f);
                EditorGUI.LabelField(metaRect, metaLine, subStyle);
            }
        }

        // 快捷工具栏
        private void DrawQuickActionsToolbar(ActionRouteSetAsset asset)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("路由集健康体检", EditorStyles.miniButton, GUILayout.Height(24f)))
                    PerformRouteSetHealthCheck(asset);
            }
        }

        // 卡片一 领域与基础配置
        private void DrawSettingsCard(ActionRouteSetAsset asset, int immediateCount, int deferredCount, int inputTriggerCount, int autoTriggerCount)
        {
            Color accentColor = new Color(0.35f, 0.70f, 0.95f, 1f);
            BeginCard("领域与配置规范", ref _settingsExpanded, accentColor);
            if (_settingsExpanded)
            {
                EditorGUI.indentLevel++;

                EditorGUILayout.Space(4f);

                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    EditorGUILayout.LabelField("路由集规则特征分布", EditorStyles.boldLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"裁决时机: 即时裁决 {immediateCount} 条     延迟裁决 {deferredCount} 条");
                    }
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"触发类型: 玩家输入 {inputTriggerCount} 条     自动窗口 {autoTriggerCount} 条");
                    }
                }

                EditorGUI.indentLevel--;
            }
            EndCard(_settingsExpanded);
        }

        // 卡片二 路由大盘
        private void DrawRoutesCard(ActionRouteSetAsset asset, int totalRoutes, int immediateCount, int deferredCount)
        {
            string statsBadge = $"共 {totalRoutes} 条 即时 {immediateCount} 延迟 {deferredCount}";
            Color accentColor = new Color(0.25f, 0.65f, 0.95f, 1f);

            BeginCard($"路由列表大盘  {statsBadge}", ref _routesExpanded, accentColor);
            if (_routesExpanded)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("全部展开", EditorStyles.miniButtonLeft, GUILayout.Height(20f)))
                    {
                        SetAllRoutesExpanded(true);
                    }
                    if (GUILayout.Button("全部折叠", EditorStyles.miniButtonMid, GUILayout.Height(20f)))
                    {
                        SetAllRoutesExpanded(false);
                    }
                    if (GUILayout.Button("新增路由", EditorStyles.miniButtonRight, GUILayout.Height(20f)))
                    {
                        AddNewRoute();
                    }
                }

                EditorGUILayout.Space(4f);

                if (totalRoutes == 0)
                {
                    EditorGUILayout.HelpBox("当前路由集暂无配置任何路由项 挂载此集合的动作将无法获得派生流转能力", MessageType.Info);
                }
                else
                {
                    for (int i = 0; i < totalRoutes; i++)
                    {
                        SerializedProperty routeElem = _routesProp.GetArrayElementAtIndex(i);
                        EditorGUILayout.PropertyField(routeElem, true);
                        EditorGUILayout.Space(2f);
                    }
                }
            }
            EndCard(_routesExpanded);
        }

        // 统计数据采集
        private static void GatherRouteStatistics(ActionRouteSetAsset asset, out int totalRoutes, out int totalActions, out int validActions, out int totalEvents, out int immediateCount, out int deferredCount, out int inputTriggerCount, out int autoTriggerCount)
        {
            totalRoutes = asset.Routes != null ? asset.Routes.Count : 0;
            totalActions = 0;
            validActions = 0;
            totalEvents = 0;
            immediateCount = 0;
            deferredCount = 0;
            inputTriggerCount = 0;
            autoTriggerCount = 0;

            if (asset.Routes == null) return;

            for (int i = 0; i < asset.Routes.Count; i++)
            {
                var route = asset.Routes[i];
                if (route == null) continue;

                if (route.ArbitrationTiming == RouteArbitrationTiming.Immediate) immediateCount++;
                else deferredCount++;

                if (route.TriggerStrategy is IntentCommandTrigger) inputTriggerCount++;
                else if (route.TriggerStrategy is AutoTransitionTrigger || route.TriggerStrategy is ConditionOnlyTrigger) autoTriggerCount++;

                if (route.Targets != null)
                {
                    for (int t = 0; t < route.Targets.Count; t++)
                    {
                        var target = route.Targets[t];
                        if (target is ActionRouteTarget act)
                        {
                            totalActions++;
                            if (act.Action != null) validActions++;
                        }
                        else if (target is EventRouteTarget)
                        {
                            totalEvents++;
                        }
                    }
                }
            }
        }

        // 领域显示名转换
        

        // 触发策略输入条件提取辅助
        

        // 怪物非法配置检测
        

        // 一键清理怪物非法配置
        

        // 路由集健康体检
        private void PerformRouteSetHealthCheck(ActionRouteSetAsset asset)
        {
            int invalid = 0;
            foreach (var route in asset.Routes) if (route == null || !route.IsValid() || route.TriggerStrategy == null) invalid++;
            EditorUtility.DisplayDialog("路由集健康体检结果", $"共 {asset.Routes.Count} 条路由，发现 {invalid} 条无效配置。", "确定");
        }

        // 批量折叠展开控制
        private void SetAllRoutesExpanded(bool expand)
        {
            if (_routesProp == null || !_routesProp.isArray) return;
            for (int i = 0; i < _routesProp.arraySize; i++)
            {
                _routesProp.GetArrayElementAtIndex(i).isExpanded = expand;
            }
        }

        // 新增路由
        private void AddNewRoute()
        {
            if (_routesProp == null || !_routesProp.isArray) return;
            int newIdx = _routesProp.arraySize;
            _routesProp.InsertArrayElementAtIndex(newIdx);
            var newRoute = _routesProp.GetArrayElementAtIndex(newIdx);
            newRoute.boxedValue = new ActionRoute();
            newRoute.isExpanded = true;
            serializedObject.ApplyModifiedProperties();
        }

        // 辅助卡片容器
        private static void BeginCard(string title, ref bool isExpanded, Color headerAccentColor)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);

            Rect headerRect = EditorGUILayout.GetControlRect(false, 22f);
            Color headerBg = EditorGUIUtility.isProSkin
                ? new Color(0.18f, 0.22f, 0.26f, 0.75f)
                : new Color(0.85f, 0.88f, 0.92f, 0.85f);

            EditorGUI.DrawRect(headerRect, headerBg);
            EditorGUI.DrawRect(new Rect(headerRect.x, headerRect.y, 4f, headerRect.height), headerAccentColor);

            Rect foldoutRect = new Rect(headerRect.x + 8f, headerRect.y + 2f, headerRect.width - 16f, 18f);
            isExpanded = EditorGUI.Foldout(foldoutRect, isExpanded, title, true, EditorStyles.boldLabel);

            if (isExpanded)
            {
                EditorGUILayout.Space(4f);
            }
        }

        private static void EndCard(bool isExpanded)
        {
            if (isExpanded)
            {
                EditorGUILayout.Space(4f);
            }
            EditorGUILayout.EndVertical();
        }
    }
}
