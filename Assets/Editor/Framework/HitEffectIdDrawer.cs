using System;
using System.Collections.Generic;
using Game.Framework;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Framework
{
    // 命中效果编号属性绘制器
    // 支持按角色工作区上下文过滤专属条目 并支持一键切换全局列表
    [CustomPropertyDrawer(typeof(HitEffectIdAttribute))]
    public class HitEffectIdDrawer : PropertyDrawer
    {
        private static string[] _allHitEffectNames;
        private static int[] _allHitEffectIds;
        private static readonly Dictionary<string, (string[] names, int[] ids)> _scopedCache = new Dictionary<string, (string[] names, int[] ids)>(StringComparer.OrdinalIgnoreCase);

        // 记录属性实例是否强制查看全局
        private static bool _globalViewMode = false;

        static HitEffectIdDrawer()
        {
            Game.Editor.Combat.HitEffectEditorSource.Changed += () => { _allHitEffectNames = null; _scopedCache.Clear(); };
        }

        // 所有候选来自正式SO目录，保留原有工作区过滤和ID字段。
        public static void LoadHitEffectData()
        {
            _scopedCache.Clear();
            var entries = Game.Editor.Combat.HitEffectEditorSource.Definitions;
            var names = new List<string> { "无效果 0" };
            var ids = new List<int> { 0 };
            foreach (var item in entries)
            {
                names.Add($"{item.Id}  {Game.Editor.Combat.HitEffectEditorSource.WorkspaceLabel(item.WorkspaceId)}/{item.Name}");
                ids.Add(item.Id);
            }
            _allHitEffectNames = names.ToArray();
            _allHitEffectIds = ids.ToArray();
        }

        // 作用域按稳定工作区ID匹配，不再维护另一份角色别名清单。
        private static (string[] names, int[] ids) GetScopedHitEffects(string workspaceId)
        {
            if (_scopedCache.TryGetValue(workspaceId, out var cached)) return cached;
            var names = new List<string> { "无效果 0" };
            var ids = new List<int> { 0 };
            foreach (var item in Game.Editor.Combat.HitEffectEditorSource.Definitions)
            {
                if (item.WorkspaceId != workspaceId) continue;
                names.Add($"{item.Id}  {item.Name}");
                ids.Add(item.Id);
            }
            var result = (names.ToArray(), ids.ToArray());
            _scopedCache[workspaceId] = result;
            return result;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.Integer)
            {
                EditorGUI.PropertyField(position, property, label);
                return;
            }

            if (_allHitEffectNames == null)
            {
                LoadHitEffectData();
            }

            EditorGUI.BeginProperty(position, label, property);

            if (_allHitEffectNames == null || _allHitEffectNames.Length == 0)
            {
                property.intValue = EditorGUI.IntField(position, label, property.intValue);
                EditorGUI.EndProperty();
                return;
            }

            // 识别当前载体资产所属的角色
            string activeCharName = string.Empty;
            var targetObj = property.serializedObject != null ? property.serializedObject.targetObject : null;
            if (targetObj != null)
            {
                string assetPath = AssetDatabase.GetAssetPath(targetObj);
                if (!string.IsNullOrEmpty(assetPath))
                {
                    string normalized = assetPath.Replace('\\', '/');
                    foreach (var workspace in Game.Editor.Combat.HitEffectEditorSource.Workspaces.Workspaces)
                    {
                        if (workspace == null || string.IsNullOrEmpty(workspace.FolderName)) continue;
                        string folder = workspace.FolderName.Replace('\\', '/').TrimEnd('/');
                        folder = folder.Substring(folder.LastIndexOf('/') + 1);
                        if (normalized.IndexOf("/" + folder + "/", StringComparison.OrdinalIgnoreCase) < 0) continue;
                        if (!string.IsNullOrEmpty(activeCharName)) { activeCharName = string.Empty; break; }
                        activeCharName = workspace.Id;
                    }
                }
            }

            // 决定当前生效的条目列表
            string[] displayNames = _allHitEffectNames;
            int[] displayIds = _allHitEffectIds;
            bool isScopedActive = false;

            if (!string.IsNullOrEmpty(activeCharName) && !_globalViewMode)
            {
                var scoped = GetScopedHitEffects(activeCharName);
                if (scoped.names != null && scoped.names.Length > 1)
                {
                    displayNames = scoped.names;
                    displayIds = scoped.ids;
                    isScopedActive = true;
                }
            }

            // 动态按钮宽度计算
            float refreshBtnWidth = position.width < 220f ? 28f : 36f;
            float toggleBtnWidth = position.width < 220f ? 28f : 36f;
            float spacing = 2f;
            float totalBtnWidth = refreshBtnWidth + toggleBtnWidth + spacing;

            var popupRect = new Rect(position.x, position.y, position.width - totalBtnWidth - spacing, position.height);
            var toggleRect = new Rect(position.x + position.width - totalBtnWidth, position.y, toggleBtnWidth, position.height);
            var refreshRect = new Rect(position.x + position.width - refreshBtnWidth, position.y, refreshBtnWidth, position.height);

            int currentVal = property.intValue;
            int currentIndex = Array.IndexOf(displayIds, currentVal);

            // 如果当前值不在专属过滤列表内部 临时显示当前编号
            int popupIndex;
            if (currentIndex >= 0)
            {
                popupIndex = currentIndex;
            }
            else
            {
                // 当前值属于其他角色或者未匹配条目
                popupIndex = 0;
            }

            string popupLabel = label.text;
            if (isScopedActive)
            {
                popupLabel = label.text + " 专属";
            }

            int newIndex = EditorGUI.Popup(popupRect, popupLabel, popupIndex, displayNames);
            if (newIndex != popupIndex && newIndex >= 0 && newIndex < displayIds.Length)
            {
                property.intValue = displayIds[newIndex];
            }

            // 作用域切换按钮
            string toggleTitle = _globalViewMode ? "专" : "全";
            string toggleTooltip = _globalViewMode ? "切换为当前角色专属条目过滤" : "切换为全局所有角色完整列表";
            if (GUI.Button(toggleRect, new GUIContent(toggleTitle, toggleTooltip)))
            {
                _globalViewMode = !_globalViewMode;
            }

            // 刷新配表按钮
            if (GUI.Button(refreshRect, new GUIContent("刷", "刷新公共工作区与命中效果目录")))
            {
                LoadHitEffectData();
            }

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            return EditorGUIUtility.singleLineHeight;
        }
    }
}
