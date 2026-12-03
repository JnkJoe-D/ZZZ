using System;
using System.Collections.Generic;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ActionSystem.Editor
{
    /// <summary>接入既有多态字段绘制，不增加运行时字段或更改序列化类型。</summary>
    public static class InputRouteFieldDrawers
    {
        private enum FieldKind { None, Definition, Phase }
        private const float HelpHeight = 36f;

        private static FieldKind GetKind(SerializedProperty property)
        {
            var parent = GetParent(property);
            if (parent == null || parent.propertyType != SerializedPropertyType.ManagedReference) return FieldKind.None;
            object value = parent.managedReferenceValue;
            if (value is IntentCommandTrigger)
            {
                if (property.name == nameof(IntentCommandTrigger.RequiredInput)) return FieldKind.Definition;
                if (property.name == nameof(IntentCommandTrigger.RequiredPhase)) return FieldKind.Phase;
            }
            return GetInputReference(property) != null ? FieldKind.Definition : FieldKind.None;
        }

        private static InputDefinitionReferenceAttribute GetInputReference(SerializedProperty property)
        {
            var parent = GetParent(property);
            if (parent == null || parent.propertyType != SerializedPropertyType.ManagedReference) return null;
            var field = parent.managedReferenceValue?.GetType().GetField(property.name,
                BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic);
            return field?.FieldType == typeof(InputDefinition) ?
                field.GetCustomAttribute<InputDefinitionReferenceAttribute>() : null;
        }

        public static float GetHeight(SerializedProperty property)
        {
            var kind = GetKind(property);
            if (kind == FieldKind.None) return EditorGUI.GetPropertyHeight(property, true);
            string warning = GetWarning(property, kind);
            return EditorGUIUtility.singleLineHeight + (string.IsNullOrEmpty(warning) ? 0f :
                EditorGUIUtility.standardVerticalSpacing + HelpHeight);
        }

        public static void Draw(Rect position, SerializedProperty property)
        {
            var kind = GetKind(property);
            if (kind == FieldKind.None) { EditorGUI.PropertyField(position, property, true); return; }
            EditorGUI.BeginProperty(position, GUIContent.none, property);
            var line = new Rect(position.x, position.y, position.width, EditorGUIUtility.singleLineHeight);
            var control = EditorGUI.PrefixLabel(line, new GUIContent(kind == FieldKind.Phase ? "触发阶段" : "输入定义"));
            var snapshot = InputEditorContext.Get(property.serializedObject.targetObject);
            string warning = GetWarning(property, kind);
            string caption = kind == FieldKind.Phase ? ((InputPhase)property.intValue).ToString() :
                DefinitionName(property.objectReferenceValue as InputDefinition);
            if (!string.IsNullOrEmpty(warning)) caption += "（需修正）";
            bool canChoose = snapshot != null;
            if (kind == FieldKind.Phase)
                canChoose &= TryGetPhaseOption(property, snapshot, out var option) && option.CanSelect;
            using (new EditorGUI.DisabledScope(!canChoose))
                if (GUI.Button(control, new GUIContent(caption, warning), EditorStyles.popup))
                {
                    if (kind == FieldKind.Phase) ShowPhases(control, property, snapshot);
                    else ShowInputs(control, property, snapshot, GetInputReference(property)?.ValueKind);
                }
            if (!string.IsNullOrEmpty(warning))
                EditorGUI.HelpBox(new Rect(position.x, line.yMax + EditorGUIUtility.standardVerticalSpacing,
                    position.width, HelpHeight), warning, MessageType.Warning);
            EditorGUI.EndProperty();
        }

        private static string GetWarning(SerializedProperty property, FieldKind kind)
        {
            var snapshot = InputEditorContext.Get(property.serializedObject.targetObject);
            if (snapshot == null) return null; // 上方上下文卡片统一提示。
            InputDefinition definition = kind == FieldKind.Phase ?
                GetParent(property)?.FindPropertyRelative(nameof(IntentCommandTrigger.RequiredInput))?.objectReferenceValue as InputDefinition :
                property.objectReferenceValue as InputDefinition;
            if (definition == null) return "请先选择输入定义；现有阶段不会自动修改。";
            if (!snapshot.TryGet(definition, out var option)) return "该输入未登记在当前绑定集，原引用保留。";
            if (option.IsAmbiguous) return "当前绑定集重复登记了该输入，请先修正绑定集。";
            if (!option.CanSelect) return "该输入当前没有可用映射，请在输入配置中查看诊断。";
            var requiredKind = GetInputReference(property)?.ValueKind;
            if (requiredKind.HasValue && definition.ValueKind != requiredKind.Value)
                return $"该字段需要 {requiredKind.Value} 类型输入，原引用保留。";
            if (kind == FieldKind.Phase && !option.Supports((InputPhase)property.intValue))
                return "当前绑定集不支持此阶段，请明确选择其他阶段；原值保留。";
            return null;
        }

        private static void ShowInputs(Rect rect, SerializedProperty property,
            InputEditorContext.Snapshot snapshot, InputValueKind? requiredKind)
        {
            var all = new List<SelectionPopupItem> { new("<无 / 清除输入>", null) };
            var groups = new Dictionary<InputValueKind, List<SelectionPopupItem>>();
            foreach (var option in snapshot.Options)
            {
                var definition = option.Definition;
                if (requiredKind.HasValue && definition.ValueKind != requiredKind.Value) continue;
                string phaseLabel = InputBindingValidation.PhaseLabel(option.Validation.Capabilities.SupportedPhases);
                string tooltip = option.IsAmbiguous ? "同一输入定义重复登记。" :
                    string.Join("\n", option.Validation.Errors) + "\n" + string.Join("\n", option.Validation.Warnings);
                var item = new SelectionPopupItem(DefinitionName(definition), definition,
                    option.Binding.CodeName + " · " + phaseLabel, definition.ValueKind.ToString(),
                    searchText: DefinitionName(definition) + " " + definition.name + " " + option.Binding.CodeName,
                    isDisabled: !option.CanSelect, tooltip: tooltip);
                all.Add(item);
                if (!groups.TryGetValue(definition.ValueKind, out var list)) groups.Add(definition.ValueKind, list = new List<SelectionPopupItem>());
                list.Add(item);
            }
            var pages = new List<SelectionPopupPage> { new("全部", all) };
            foreach (var group in groups) pages.Add(new SelectionPopupPage(group.Key.ToString(), group.Value));
            Object owner = property.serializedObject.targetObject;
            string path = property.propertyPath;
            PopupWindow.Show(rect, new SelectionPopup(pages,
                item => SetDefinition(owner, path, item.Value as InputDefinition), property.objectReferenceValue));
        }

        private static void ShowPhases(Rect rect, SerializedProperty property, InputEditorContext.Snapshot snapshot)
        {
            if (!TryGetPhaseOption(property, snapshot, out var option)) return;
            var menu = new GenericMenu();
            Object owner = property.serializedObject.targetObject;
            string path = property.propertyPath;
            foreach (InputPhase phase in Enum.GetValues(typeof(InputPhase)))
            {
                if (!option.Supports(phase)) continue;
                int value = (int)phase;
                menu.AddItem(new GUIContent(phase.ToString()), property.intValue == value, () => SetPhase(owner, path, value));
            }
            menu.DropDown(rect);
        }

        private static bool TryGetPhaseOption(SerializedProperty property, InputEditorContext.Snapshot snapshot,
            out InputEditorContext.InputOption option)
        {
            var input = GetParent(property)?.FindPropertyRelative(nameof(IntentCommandTrigger.RequiredInput));
            if (snapshot != null && snapshot.TryGet(input?.objectReferenceValue as InputDefinition, out option)) return true;
            option = null;
            return false;
        }

        private static SerializedProperty GetParent(SerializedProperty property)
        {
            int dot = property.propertyPath.LastIndexOf('.');
            return dot < 0 ? null : property.serializedObject.FindProperty(property.propertyPath.Substring(0, dot));
        }

        private static void SetDefinition(Object owner, string path, InputDefinition definition)
        {
            if (owner == null) return;
            using (var serialized = new SerializedObject(owner))
            {
                var property = serialized.FindProperty(path);
                if (property == null || property.propertyType != SerializedPropertyType.ObjectReference) return;
                property.objectReferenceValue = definition;
                serialized.ApplyModifiedProperties(); // 只修改用户选中的字段，保留原阶段。
            }
        }

        private static void SetPhase(Object owner, string path, int value)
        {
            if (owner == null) return;
            using (var serialized = new SerializedObject(owner))
            {
                var property = serialized.FindProperty(path);
                if (property == null || property.propertyType != SerializedPropertyType.Enum) return;
                property.intValue = value;
                serialized.ApplyModifiedProperties();
            }
        }

        private static string DefinitionName(InputDefinition definition) => definition == null ? "<未选择>" :
            string.IsNullOrWhiteSpace(definition.SemanticName) ? definition.name : definition.SemanticName;
    }
}
