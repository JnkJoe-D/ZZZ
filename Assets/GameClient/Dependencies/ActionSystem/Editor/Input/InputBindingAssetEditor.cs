using ActionSystem.InputSystem;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    [CustomEditor(typeof(InputBindingAsset))]
    public sealed class InputBindingAssetEditor : UnityEditor.Editor
    {
        private InputBindingValidation _validation;
        private int _dirtyCount = -1;

        private void OnEnable()
        {
            Undo.undoRedoPerformed += Invalidate;
            EditorApplication.projectChanged += Invalidate;
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= Invalidate;
            EditorApplication.projectChanged -= Invalidate;
        }

        private void Invalidate() { _dirtyCount = -1; Repaint(); }

        public override void OnInspectorGUI()
        {
            var asset = (InputBindingAsset)target;
            int version = EditorUtility.GetDirtyCount(asset);
            if (_validation == null || _dirtyCount != version)
            {
                _validation = InputBindingValidation.Analyze(asset);
                _dirtyCount = version;
            }
            EditorGUILayout.LabelField("ActionSystem 输入绑定集", EditorStyles.boldLabel);
            using (new EditorGUI.DisabledScope(true))
                EditorGUILayout.ObjectField("源输入资产", asset.EditorSourceAsset, typeof(UnityEngine.InputSystem.InputActionAsset), false);
            EditorGUILayout.LabelField("输入条目", asset.Bindings.Count.ToString());
            EditorGUILayout.LabelField("配置诊断", $"{_validation.ErrorCount} 错误 / {_validation.WarningCount} 提示");
            EditorGUILayout.Space(6f);
            if (GUILayout.Button("打开输入配置编辑器", GUILayout.Height(30f))) ActionInputEditorWindow.Open(asset);
            foreach (string warning in _validation.Warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
            foreach (string error in _validation.Errors) EditorGUILayout.HelpBox(error, MessageType.Error);
            if (_validation.ErrorCount > _validation.Errors.Count)
                EditorGUILayout.HelpBox("部分输入条目尚未配齐，请在独立编辑器中查看详情。", MessageType.Warning);
        }
    }
}
