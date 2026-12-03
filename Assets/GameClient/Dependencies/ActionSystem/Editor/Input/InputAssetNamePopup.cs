using System;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>仅输入资产名称，保存位置由输入设置决定。</summary>
    internal sealed class InputAssetNamePopup : PopupWindowContent
    {
        private readonly string _title;
        private readonly Func<string, string> _preview;
        private readonly Action<string> _create;
        private string _name;
        private string _error;
        private bool _focus = true;

        public InputAssetNamePopup(string title, string initialName, Func<string, string> preview, Action<string> create)
        { _title = title; _name = initialName; _preview = preview; _create = create; }

        public override Vector2 GetWindowSize() => new Vector2(510f, 205f);

        public override void OnGUI(Rect rect)
        {
            EditorGUILayout.LabelField(_title, EditorStyles.boldLabel);
            GUI.SetNextControlName("InputAssetName");
            _name = EditorGUILayout.TextField("名称", _name);
            if (_focus) { EditorGUI.FocusTextInControl("InputAssetName"); _focus = false; }
            EditorGUILayout.LabelField(_preview(_name), EditorStyles.wordWrappedMiniLabel, GUILayout.Height(42f));
            if (!string.IsNullOrEmpty(_error)) EditorGUILayout.HelpBox(_error, MessageType.Error);
            bool enter = Event.current.type == EventType.KeyDown && Event.current.keyCode == KeyCode.Return;
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("取消")) { editorWindow.Close(); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("创建") || enter)
                {
                    try { ActionInputEditorSettings.ValidateName(_name); _create(_name); }
                    catch (Exception error) { _error = error.Message; editorWindow.Repaint(); return; }
                    editorWindow.Close();
                    GUIUtility.ExitGUI();
                }
            }
        }
    }
}
