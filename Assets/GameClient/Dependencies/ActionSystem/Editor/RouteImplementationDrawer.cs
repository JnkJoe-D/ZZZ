// 提炼来源：Assets/Editor/Framework/SubclassSelectorDrawer.cs。保留原交互/配置语义，项目依赖通过通用契约替换。
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>
    /// RouteImplementationAttribute 的自定义属性绘制器。
    /// 为 SerializeReference 字段/列表提供搜索与分类选择；类型范围由字段声明约束。
    /// </summary>
    [CustomPropertyDrawer(typeof(RouteImplementationAttribute))]
    public sealed class RouteImplementationDrawer : PropertyDrawer
    {
        // 缓存不同基类/接口下的所有子类型，避免频繁反射检索，保证流畅度
        private static readonly Dictionary<Type, IReadOnlyList<SelectionPopupPage>> TypePagesCache = new();

        public override void OnGUI(Rect position, SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.ManagedReference)
            {
                EditorGUI.LabelField(position, label.text, "仅用于 SerializeReference 字段。");
                return;
            }

            EditorGUI.BeginProperty(position, label, property);

            // 1. 获取目标多态类型（如果是 List/Array，则为元素类型）
            Type targetType = ((RouteImplementationAttribute)attribute).BaseType;
            if (targetType == null)
            {
                EditorGUI.LabelField(position, label.text, "Unknown field type.");
                EditorGUI.EndProperty();
                return;
            }

            bool hasValue = property.managedReferenceValue != null;
            string currentTypeName = GetCurrentTypeName(property);

            Rect currentRect = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);

            if (!hasValue)
            {
                // 2. 空值状态：在当前行绘制前缀 Label 和下拉选择按钮
                Rect controlRect = EditorGUI.PrefixLabel(currentRect, label);
                if (GUI.Button(controlRect, "<Null>", EditorStyles.popup))
                {
                    ShowTypeSelectionPanel(controlRect, property, targetType);
                }
            }
            else
            {
                // 3. 有值状态：头部仅绘制折叠箭头与具体类名，去除右侧悬浮按钮以防止点击冲突
                GUIContent headerLabel = new GUIContent($"{label.text} ({currentTypeName})");
                property.isExpanded = EditorGUI.Foldout(currentRect, property.isExpanded, headerLabel, true);

                if (property.isExpanded)
                {
                    EditorGUI.indentLevel++;
                    currentRect.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

                    // 4. 将具体的类型选择框作为折叠内容的第一行绘制在里面
                    Rect typeDropdownRect = new Rect(currentRect.x, currentRect.y, currentRect.width, EditorGUIUtility.singleLineHeight);
                    Rect controlRect = EditorGUI.PrefixLabel(typeDropdownRect, new GUIContent("Type"));
                    if (GUI.Button(controlRect, currentTypeName, EditorStyles.popup))
                    {
                        ShowTypeSelectionPanel(controlRect, property, targetType);
                    }

                    currentRect.y += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

                    // 5. 迭代绘制派生类实例的其他具体可序列化字段
                    SerializedProperty endProperty = property.GetEndProperty();
                    SerializedProperty childProperty = property.Copy();
                    bool enterChildren = true;

                    while (childProperty.NextVisible(enterChildren) && !SerializedProperty.EqualContents(childProperty, endProperty))
                    {
                        enterChildren = false; // 只对最外层子级深入，防止重复

                        float childHeight = InputRouteFieldDrawers.GetHeight(childProperty);
                        if (childHeight <= 0f) continue;
                        Rect childRect = new Rect(currentRect.x, currentRect.y, currentRect.width, childHeight);

                        InputRouteFieldDrawers.Draw(childRect, childProperty);
                        currentRect.y += childHeight + EditorGUIUtility.standardVerticalSpacing;
                    }

                    EditorGUI.indentLevel--;
                }
            }

            EditorGUI.EndProperty();
        }

        public override float GetPropertyHeight(SerializedProperty property, GUIContent label)
        {
            if (property.propertyType != SerializedPropertyType.ManagedReference)
            {
                return EditorGUIUtility.singleLineHeight;
            }

            if (property.managedReferenceValue == null)
            {
                return EditorGUIUtility.singleLineHeight;
            }

            float height = EditorGUIUtility.singleLineHeight; // Header Foldout 行高

            if (property.isExpanded)
            {
                // 增加内部 "Type" 下拉框的高度
                height += EditorGUIUtility.singleLineHeight + EditorGUIUtility.standardVerticalSpacing;

                SerializedProperty endProperty = property.GetEndProperty();
                SerializedProperty childProperty = property.Copy();
                bool enterChildren = true;

                while (childProperty.NextVisible(enterChildren) && !SerializedProperty.EqualContents(childProperty, endProperty))
                {
                    enterChildren = false;

                    float childHeight = InputRouteFieldDrawers.GetHeight(childProperty);
                    if (childHeight > 0f) height += childHeight + EditorGUIUtility.standardVerticalSpacing;
                }
            }

            return height;
        }

        private static string GetCurrentTypeName(SerializedProperty property)
        {
            string fullTypeName = property.managedReferenceFullTypename;
            if (string.IsNullOrEmpty(fullTypeName)) return string.Empty;

            int splitIndex = fullTypeName.IndexOf(' ');
            if (splitIndex < 0) return fullTypeName;

            string assemblyName = fullTypeName.Substring(0, splitIndex);
            string realTypeName = fullTypeName.Substring(splitIndex + 1);

            // 尝试通过完整程序集限定名称获取 Type
            Type type = Type.GetType($"{realTypeName}, {assemblyName}");
            if (type == null)
            {
                // 兜底：从所有加载的程序集中查找类型
                type = AppDomain.CurrentDomain.GetAssemblies()
                    .Select(a => a.GetType(realTypeName))
                    .FirstOrDefault(t => t != null);
            }

            if (type != null)
            {
                return GetFormattedDisplayName(type);
            }

            // 兜底：截取类名去掉命名空间
            int lastDot = realTypeName.LastIndexOf('.');
            return lastDot >= 0 ? realTypeName.Substring(lastDot + 1) : realTypeName;
        }

        private static string GetFormattedDisplayName(Type type)
        {
            var attr = type.GetCustomAttribute<SubclassDisplayNameAttribute>();
            return !string.IsNullOrEmpty(attr?.DisplayName) ? attr.DisplayName : type.Name;
        }

        private static IReadOnlyList<SelectionPopupPage> GetTypePages(Type baseType)
        {
            if (TypePagesCache.TryGetValue(baseType, out var pages)) return pages;
            var groups = TypeCache.GetTypesDerivedFrom(baseType)
                .Where(type => type.IsClass && !type.IsAbstract && !type.ContainsGenericParameters &&
                    type.IsSerializable && !typeof(UnityEngine.Object).IsAssignableFrom(type) &&
                    type.GetConstructor(Type.EmptyTypes) != null && !(type.Namespace?.Contains(".Samples") ?? false))
                .GroupBy(type => type.GetCustomAttribute<SelectionCategoryAttribute>(true)?.Name ?? "其他")
                .OrderBy(group => group.Key, StringComparer.Ordinal);
            var all = new List<SelectionPopupItem> { new SelectionPopupItem("<无 / 清空>", null, "Null None 清空") };
            var categorized = new List<SelectionPopupPage>();
            foreach (var group in groups)
            {
                var items = group.OrderBy(GetFormattedDisplayName, StringComparer.Ordinal)
                    .ThenBy(type => type.FullName, StringComparer.Ordinal)
                    .Select(type => new SelectionPopupItem(GetFormattedDisplayName(type), type,
                        $"{GetFormattedDisplayName(type)} {type.FullName} {group.Key}")).ToList();
                all.AddRange(items);
                categorized.Add(new SelectionPopupPage(group.Key, items));
            }
            var result = new List<SelectionPopupPage> { new SelectionPopupPage("全部", all) };
            result.AddRange(categorized);
            TypePagesCache[baseType] = result;
            return result;
        }

        private static void ShowTypeSelectionPanel(Rect position, SerializedProperty property, Type targetType)
        {
            // 不跨弹窗保留 SerializedProperty；选择时重新按路径查找，支持 Undo 与字段重建。
            var targets = property.serializedObject.targetObjects;
            string path = property.propertyPath;
            var selectedType = property.managedReferenceValue?.GetType();
            PopupWindow.Show(position, new SelectionPopup(GetTypePages(targetType), item =>
            {
                if (targets.Any(target => target == null)) return;
                var serialized = new SerializedObject(targets);
                serialized.Update();
                var destination = serialized.FindProperty(path);
                if (destination == null || destination.propertyType != SerializedPropertyType.ManagedReference) return;
                var type = item.Value as Type;
                if (!destination.hasMultipleDifferentValues && destination.managedReferenceValue?.GetType() == type) return;
                object instance;
                try
                {
                    instance = type == null ? null : Activator.CreateInstance(type);
                }
                catch (Exception e)
                {
                    Debug.LogError($"[ActionSystem] 无法创建配置类型 {type}: {e}");
                    return;
                }
                Undo.RecordObjects(targets, "选择配置类型");
                destination.managedReferenceValue = instance;
                destination.isExpanded = instance != null;
                serialized.ApplyModifiedProperties();
                if (targetType == typeof(IRouteTrigger))
                    foreach (var target in targets) ActionEditorSources.InvalidateRouteWindows(target);
            }, selectedType));
        }
    }
}
