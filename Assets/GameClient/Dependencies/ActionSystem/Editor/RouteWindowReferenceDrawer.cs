// 提炼来源：Assets/Editor/Framework/ComboWindowTagDrawer.cs。
// 现代化升级：支持点击呼出高级弹窗选择器（带搜索、类型过滤、分类徽章、起止时间与帧范围），告别朴素的单列 Popup。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using ATEditor;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>
    /// RouteWindowReferenceAttribute 及 RouteWindow 的自定义属性绘制器。
    /// 读取当前时间轴中的路由窗口，支持通过 AllowedTypes 进行多态类型筛选。
    /// 点击后呼出高颜值、富元数据的通用选择面板（支持搜索、分类、时间与帧范围展示）。
    /// </summary>
    [CustomPropertyDrawer(typeof(RouteWindowReferenceAttribute))]
    public sealed class RouteWindowReferenceDrawer : PropertyDrawer
    {
        private const float HelpBoxHeight = 26f;
        private static readonly GUIContent RefreshContent = new GUIContent(
            EditorGUIUtility.IconContent("Refresh").image, "重新读取时间轴中的路由窗口（同一资产的所有窗口字段共用）");

        private sealed class WindowDetail
        {
            public RouteWindow Window;
            public float StartTime;
            public float Duration;
            public float EndTime => StartTime + Duration;
            public bool HasTimeInfo;
            public bool IsCompatible;
            public string SourceClipName;
        }

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType == SerializedPropertyType.ManagedReference)
            {
                const float buttonWidth = 22f;
                var refreshRect = new Rect(position.xMax - buttonWidth, position.y,
                    buttonWidth, EditorGUIUtility.singleLineHeight);
                if (GUI.Button(refreshRect, RefreshContent, EditorStyles.miniButton))
                {
                    ActionEditorSources.InvalidateRouteWindows(property.serializedObject.targetObject);
                    GUIUtility.ExitGUI();
                }
                position.width -= buttonWidth + EditorGUIUtility.standardVerticalSpacing;
                Type[] allowedTypes = (attribute as RouteWindowReferenceAttribute)?.AllowedTypes;
                DrawManagedReference(position, property, label, allowedTypes);
                return;
            }

            EditorGUI.PropertyField(position, property, label, true);
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            if (property.propertyType == SerializedPropertyType.ManagedReference)
            {
                Type[] allowedTypes = (attribute as RouteWindowReferenceAttribute)?.AllowedTypes;
                return GetManagedReferenceHeight(property, allowedTypes);
            }

            return EditorGUI.GetPropertyHeight(property, label, true);
        }

        private void DrawManagedReference(Rect position, SerializedProperty property, GUIContent label, Type[] allowedTypes)
        {
            EditorGUI.BeginProperty(position, label, property);

            // 1. 搜集当前资产时间轴中的窗口明细
            var details = CollectWindowDetails(property.serializedObject.targetObject, allowedTypes);
            RouteWindow currentWindow = property.managedReferenceValue as RouteWindow;

            // 2. 状态校验：是否兼容类型、是否在时间轴中存在
            bool isTypeCompatible = true;
            if (currentWindow != null && allowedTypes != null && allowedTypes.Length > 0)
            {
                isTypeCompatible = false;
                for (int t = 0; t < allowedTypes.Length; t++)
                {
                    if (allowedTypes[t] != null && allowedTypes[t].IsAssignableFrom(currentWindow.GetType()))
                    {
                        isTypeCompatible = true;
                        break;
                    }
                }
            }

            bool isMissing = false;
            if (currentWindow != null)
            {
                isMissing = !details.Any(d => d.Window != null && d.Window.Matches(currentWindow));
            }

            // 3. 计算界面高度布局
            float y = position.y;
            Rect controlRect = new Rect(position.x, y, position.width, EditorGUIUtility.singleLineHeight);

            // 4. 构建当前按钮文本与外观
            GUIContent btnContent = BuildCurrentValueContent(currentWindow, details, isTypeCompatible, isMissing);

            // 5. 绘制前缀 Label 与现代弹窗触发按钮
            Rect fieldRect = EditorGUI.PrefixLabel(controlRect, label);

            Color prevBg = GUI.backgroundColor;
            if (!isTypeCompatible) GUI.backgroundColor = new Color(1f, 0.45f, 0.45f, 1f);
            else if (isMissing) GUI.backgroundColor = new Color(1f, 0.85f, 0.4f, 1f);

            if (GUI.Button(fieldRect, btnContent, EditorStyles.popup))
            {
                ShowWindowSelectionPopup(fieldRect, property, details, allowedTypes, currentWindow);
            }
            GUI.backgroundColor = prevBg;

            // 6. 异常警告条（不兼容或缺失）
            if (!isTypeCompatible)
            {
                y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
                Rect helpRect = new Rect(position.x, y, position.width, HelpBoxHeight);
                EditorGUI.HelpBox(helpRect, $"窗口类型不兼容！仅支持: {FormatAllowedTypes(allowedTypes)}，点击上方按钮替换。", MessageType.Error);
            }
            else if (isMissing)
            {
                y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;
                Rect helpRect = new Rect(position.x, y, position.width, HelpBoxHeight);
                EditorGUI.HelpBox(helpRect, "当前时间轴中未找到此窗口Tag。可刷新、或点击上方按钮重新绑定。", MessageType.Warning);
            }

            EditorGUI.EndProperty();
        }

        private float GetManagedReferenceHeight(SerializedProperty property, Type[] allowedTypes)
        {
            RouteWindow currentWindow = property.managedReferenceValue as RouteWindow;
            if (currentWindow == null) return EditorGUIUtility.singleLineHeight;

            bool isTypeCompatible = true;
            if (allowedTypes != null && allowedTypes.Length > 0)
            {
                isTypeCompatible = false;
                for (int t = 0; t < allowedTypes.Length; t++)
                {
                    if (allowedTypes[t] != null && allowedTypes[t].IsAssignableFrom(currentWindow.GetType()))
                    {
                        isTypeCompatible = true;
                        break;
                    }
                }
            }

            if (!isTypeCompatible)
            {
                return EditorGUIUtility.singleLineHeight + HelpBoxHeight + EditorGUIUtility.standardVerticalSpacing;
            }

            var details = CollectWindowDetails(property.serializedObject.targetObject, allowedTypes);
            bool isMissing = !details.Any(d => d.Window != null && d.Window.Matches(currentWindow));
            if (isMissing)
            {
                return EditorGUIUtility.singleLineHeight + HelpBoxHeight + EditorGUIUtility.standardVerticalSpacing;
            }

            return EditorGUIUtility.singleLineHeight;
        }

        private static GUIContent BuildCurrentValueContent(
            RouteWindow current,
            List<WindowDetail> details,
            bool isTypeCompatible,
            bool isMissing)
        {
            if (current == null)
            {
                return new GUIContent("<None> (全局 / 任意窗口) ▾", "未指定特定路由窗口，在整个动作执行期间均可触发");
            }

            string typeBadge = GetTypeBadgeName(current.GetType());
            if (!isTypeCompatible)
            {
                return new GUIContent($"[{typeBadge}] {current.Tag} [类型不兼容！] ▾", "当前窗口类型不在本触发器允许的列表中");
            }

            if (isMissing)
            {
                return new GUIContent($"[{typeBadge}] {current.Tag} [时间轴中未找到] ▾", "在关联的时间轴中未找到此窗口Tag");
            }

            var detail = details.FirstOrDefault(d => d.Window != null && d.Window.Matches(current));
            if (detail != null && detail.HasTimeInfo)
            {
                int startF = Mathf.RoundToInt(detail.StartTime * 60f);
                int endF = Mathf.RoundToInt(detail.EndTime * 60f);
                return new GUIContent($"[{typeBadge}] {current.Tag} ({detail.StartTime:0.00}s-{detail.EndTime:0.00}s, {startF}-{endF}f) ▾");
            }

            return new GUIContent($"[{typeBadge}] {current.Tag} ▾");
        }

        private void ShowWindowSelectionPopup(
            Rect activatorRect,
            SerializedProperty property,
            List<WindowDetail> details,
            Type[] allowedTypes,
            RouteWindow currentWindow)
        {
            var pages = new List<SelectionPopupPage>();

            // 1. 构建全部列表 (All Items)
            var allItems = new List<SelectionPopupItem>();

            // 置顶 None 选项
            allItems.Add(new SelectionPopupItem(
                "<None> (全局 / 任意窗口)",
                null,
                "不限制触发窗口，在动作全周期或处于默认状态时均允许触发",
                "全局",
                new Color(0.5f, 0.5f, 0.5f, 0.8f),
                "<None> 全局 任意 None Null"));

            // 若当前配置的窗口在时间轴中缺失，提供保留项
            if (currentWindow != null && !details.Any(d => d.Window != null && d.Window.Matches(currentWindow)))
            {
                allItems.Add(new SelectionPopupItem(
                    $"[已丢失] {currentWindow.Tag}",
                    currentWindow,
                    $"类型: {currentWindow.GetType().Name} | 在当前时间轴中未找到对应片段",
                    "丢失",
                    new Color(0.9f, 0.65f, 0.2f, 0.9f)));
            }

            foreach (var detail in details)
            {
                var item = CreatePopupItem(detail);
                allItems.Add(item);
            }

            pages.Add(new SelectionPopupPage("全部窗口", allItems));

            // 2. 兼容推荐页签（若有限定类型）
            if (allowedTypes != null && allowedTypes.Length > 0)
            {
                var compatibleItems = new List<SelectionPopupItem>
                {
                    allItems[0] // 包含 None 选项
                };

                foreach (var detail in details.Where(d => d.IsCompatible))
                {
                    compatibleItems.Add(CreatePopupItem(detail));
                }

                pages.Add(new SelectionPopupPage("兼容推荐", compatibleItems, $"{compatibleItems.Count - 1} 个"));
            }

            // 3. 按窗口子类型分类页签
            var groups = details.GroupBy(d => d.Window?.GetType()).Where(g => g.Key != null);
            foreach (var group in groups)
            {
                string groupTitle = GetTypeBadgeName(group.Key);
                var groupItems = new List<SelectionPopupItem> { allItems[0] };
                foreach (var detail in group)
                {
                    groupItems.Add(CreatePopupItem(detail));
                }
                pages.Add(new SelectionPopupPage(groupTitle, groupItems));
            }

            // 4. 显示弹窗
            var popup = new SelectionPopup(pages, item =>
            {
                property.serializedObject.Update();
                if (item.Value is RouteWindow rw)
                {
                    property.managedReferenceValue = rw.Clone();
                }
                else
                {
                    property.managedReferenceValue = null;
                }
                property.serializedObject.ApplyModifiedProperties();
            }, currentWindow, new Vector2(500f, 400f));

            PopupWindow.Show(activatorRect, popup);
        }

        private static SelectionPopupItem CreatePopupItem(WindowDetail detail)
        {
            var rw = detail.Window;
            string typeBadge = GetTypeBadgeName(rw.GetType());
            Color badgeColor = GetTypeBadgeColor(rw.GetType());

            string subtitle;
            if (detail.HasTimeInfo)
            {
                int startF = Mathf.RoundToInt(detail.StartTime * 60f);
                int endF = Mathf.RoundToInt(detail.EndTime * 60f);
                subtitle = $"类型: {rw.GetType().Name}  |  时间: {detail.StartTime:0.00}s - {detail.EndTime:0.00}s ({startF}f - {endF}f, 持续 {detail.Duration:0.00}s)";
            }
            else
            {
                subtitle = $"类型: {rw.GetType().Name}";
            }

            string searchText = $"{rw.Tag} {rw.GetType().Name} {typeBadge} {subtitle}";
            return new SelectionPopupItem(
                rw.Tag,
                rw,
                subtitle,
                typeBadge,
                badgeColor,
                searchText);
        }

        private static string GetTypeBadgeName(Type type)
        {
            if (type == null) return "None";
            if (typeof(BufferRouteWindow).IsAssignableFrom(type)) return "Buffer 缓冲";
            if (typeof(ExecuteRouteWindow).IsAssignableFrom(type)) return "Execute 执行";
            if (typeof(AutoRouteWindow).IsAssignableFrom(type)) return "Auto 自动";
            return type.Name.Replace("RouteWindow", "");
        }

        private static Color GetTypeBadgeColor(Type type)
        {
            if (type == null) return Color.gray;
            if (typeof(BufferRouteWindow).IsAssignableFrom(type)) return new Color(0.25f, 0.78f, 0.45f, 0.9f);
            if (typeof(ExecuteRouteWindow).IsAssignableFrom(type)) return new Color(0.28f, 0.65f, 0.98f, 0.9f);
            if (typeof(AutoRouteWindow).IsAssignableFrom(type)) return new Color(0.95f, 0.65f, 0.25f, 0.9f);
            return new Color(0.75f, 0.45f, 0.95f, 0.9f);
        }

        private static List<WindowDetail> CollectWindowDetails(UnityEngine.Object owner, Type[] allowedTypes)
        {
            var results = new List<WindowDetail>();
            if (owner == null) return results;

            // 1. 如果 owner 是 ActionConfigAsset，直接从其引用的时间轴中收集 clips
            ActionTimeline timeline = null;
            if (owner is ActionConfigAsset actionConfig)
            {
                timeline = actionConfig.Timeline;
            }

            if (timeline != null && timeline.AllTracks != null)
            {
                foreach (var track in timeline.AllTracks)
                {
                    if (track == null || track.clips == null) continue;
                    foreach (var clip in track.clips.OfType<RouteWindowClip>())
                    {
                        if (clip?.routewindow == null || !clip.routewindow.IsValid) continue;

                        bool compatible = true;
                        if (allowedTypes != null && allowedTypes.Length > 0)
                        {
                            compatible = false;
                            for (int t = 0; t < allowedTypes.Length; t++)
                            {
                                if (allowedTypes[t] != null && allowedTypes[t].IsAssignableFrom(clip.routewindow.GetType()))
                                {
                                    compatible = true;
                                    break;
                                }
                            }
                        }

                        // 如果已存在相同的 tag 和类型，合并或保留
                        var existing = results.FirstOrDefault(r => r.Window.Matches(clip.routewindow));
                        if (existing == null)
                        {
                            results.Add(new WindowDetail
                            {
                                Window = clip.routewindow.Clone(),
                                StartTime = clip.StartTime,
                                Duration = clip.Duration,
                                HasTimeInfo = true,
                                IsCompatible = compatible,
                                SourceClipName = clip.clipName
                            });
                        }
                    }
                }
            }

            // 2. 如果时间轴中没有或者需要保底查询 ActionEditorSources
            var fallbackWindows = ActionEditorSources.GetRouteWindows(owner);
            foreach (var fw in fallbackWindows)
            {
                if (fw == null || !fw.IsValid) continue;
                if (!results.Any(r => r.Window.Matches(fw)))
                {
                    bool compatible = true;
                    if (allowedTypes != null && allowedTypes.Length > 0)
                    {
                        compatible = false;
                        for (int t = 0; t < allowedTypes.Length; t++)
                        {
                            if (allowedTypes[t] != null && allowedTypes[t].IsAssignableFrom(fw.GetType()))
                            {
                                compatible = true;
                                break;
                            }
                        }
                    }

                    results.Add(new WindowDetail
                    {
                        Window = fw.Clone(),
                        HasTimeInfo = false,
                        IsCompatible = compatible
                    });
                }
            }

            return results;
        }

        private static string FormatAllowedTypes(Type[] allowedTypes)
        {
            if (allowedTypes == null || allowedTypes.Length == 0) return "任意窗口";
            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < allowedTypes.Length; i++)
            {
                if (i > 0) sb.Append(", ");
                sb.Append(allowedTypes[i].Name);
            }
            return sb.ToString();
        }
    }
}

