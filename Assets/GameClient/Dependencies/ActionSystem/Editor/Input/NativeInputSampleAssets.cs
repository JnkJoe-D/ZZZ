using System;
using System.Collections.Generic;
using ActionSystem.InputSystem;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ActionSystem.Editor
{
    /// <summary>显式补齐新样例的原生 Action 引用；不猜测导入子资产 fileID，不覆盖已配置字段。</summary>
    public static class NativeInputSampleAssets
    {
        private const string Root = "Assets/GameClient/Dependencies/ActionSystem/Samples/BuiltinInput";

        [MenuItem("Tools/ActionSystem/示例/准备包内输入样例", priority = 2200)]
        public static void Prepare()
        {
            var asset = CompleteBindings(Root + "/BuiltinInputBindings.asset", Root + "/BuiltinInput.inputactions",
                ("834dc837650e4b8fa90f081845bd712e", "63977be1-21b1-4f26-881b-032b14f5af64", "6845ecfe-a4d2-414c-9a8c-db104c05dba6"),
                ("04ee372f5b184d5cb0005d655742badd", null, "64331b9b-fe4d-4e6a-81cb-b9fa9d8192f7"));
            Selection.activeObject = asset;
            Debug.Log("[ActionSystem Sample] 原生引用已补齐。在空场景放一份 BuiltinInputHost.prefab，再放 BuiltinInputSample.prefab；本操作没有运行玩法测试。");
        }

        public static InputBindingAsset CompleteBindings(string bindingPath, string sourcePath,
            params (string EntryId, string ActionId, string HoldActionId)[] mappings)
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode)
                throw new InvalidOperationException("请退出 Play Mode 后准备输入资产。");
            AssetDatabase.ImportAsset(sourcePath, ImportAssetOptions.ForceSynchronousImport);
            var source = AssetDatabase.LoadAssetAtPath<InputActionAsset>(sourcePath);
            var bindings = AssetDatabase.LoadAssetAtPath<InputBindingAsset>(bindingPath);
            if (source == null || bindings == null)
                throw new InvalidOperationException("未找到样例输入源或绑定集：" + sourcePath + " / " + bindingPath);
            if (bindings.EditorSourceAsset != null && bindings.EditorSourceAsset != source)
                throw new InvalidOperationException("绑定集已使用其他源，已保留现有配置，请通过输入窗口编辑：" + bindingPath);

            var references = new Dictionary<Guid, InputActionReference>();
            foreach (var item in AssetDatabase.LoadAllAssetsAtPath(sourcePath))
                if (item is InputActionReference reference && reference.action != null &&
                    (reference.hideFlags & HideFlags.HideInHierarchy) == 0)
                    references[reference.action.id] = reference;
            InputActionReference Resolve(string id)
            {
                if (string.IsNullOrEmpty(id)) return null;
                if (references.TryGetValue(new Guid(id), out var reference)) return reference;
                throw new InvalidOperationException("缺少实际导入的 Action 引用：" + id + "，源：" + sourcePath);
            }
            using (var serialized = new SerializedObject(bindings))
            {
                serialized.Update();
                serialized.FindProperty("_sourceAsset").objectReferenceValue = source;
                var rows = serialized.FindProperty("_bindings");
                foreach (var mapping in mappings)
                {
                    SerializedProperty row = null;
                    for (int i = 0; i < rows.arraySize; i++)
                    {
                        var candidate = rows.GetArrayElementAtIndex(i);
                        if (candidate.FindPropertyRelative("_entryId").stringValue == mapping.EntryId) { row = candidate; break; }
                    }
                    if (row == null)
                        throw new InvalidOperationException("样例条目已移除或标识改变，已保留当前配置：" + mapping.EntryId);
                    var action = row.FindPropertyRelative("_action");
                    var hold = row.FindPropertyRelative("_holdAction");
                    if (action.objectReferenceValue == null && mapping.ActionId != null) action.objectReferenceValue = Resolve(mapping.ActionId);
                    if (hold.objectReferenceValue == null && mapping.HoldActionId != null) hold.objectReferenceValue = Resolve(mapping.HoldActionId);
                }
                serialized.ApplyModifiedProperties();
            }
            AssetDatabase.SaveAssetIfDirty(bindings);
            InputEditorContext.Invalidate(bindings);
            var validation = InputBindingValidation.Analyze(bindings);
            if (validation.ErrorCount != 0)
                Debug.LogWarning("[ActionSystem Sample] 已补齐空引用，但配置仍有 " + validation.ErrorCount + " 项错误，请在输入配置窗口检查：" + bindingPath, bindings);
            return bindings;
        }
    }
}
