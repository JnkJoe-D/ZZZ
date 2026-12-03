using ActionSystem.Editor.Workbench;
using ATEditor.Editor;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>时间轴入口和预览配置属于 ATEditor 扩展，不进入公共工作区定义。</summary>
    [InitializeOnLoad]
    public sealed class ATEditorWorkbenchModule : WorkbenchModule
    {
        static ATEditorWorkbenchModule() => WorkbenchModules.Register("ateditor", () => new ATEditorWorkbenchModule());

        public override void Register(WorkbenchRegistration registration)
        {
            registration.AddSettingsSection(new WorkbenchSettingsSection("ATEditor 时间轴与预览", DrawSettings));
        }

        private static void DrawSettings(WorkbenchContext context)
        {
            if (context?.Workspace == null) return;

            // 1. 顶部操作栏
            using (new EditorGUILayout.HorizontalScope(GUILayout.Height(28f)))
            {
                if (GUILayout.Button("🎬 打开时间轴编辑器", GUILayout.Height(26f), GUILayout.Width(160f)))
                {
                    ATEditorWindow.ShowWindow();
                    var window = EditorWindow.GetWindow<ATEditorWindow>();
                    window.SwitchWorkspace(context.Workspace.Id, true);
                }
                if (GUILayout.Button("⚙️ ATEditor 扩展配置", GUILayout.Height(26f), GUILayout.Width(150f)))
                {
                    ATWorkspaceManagerWindow.OpenWindow();
                }
                GUILayout.FlexibleSpace();
            }

            EditorGUILayout.Space(6f);

            var database = AssetDatabase.LoadAssetAtPath<ATEditorWorkspaceDatabase>(ATEditorWorkspaceDatabase.DefaultAssetPath);
            if (database == null)
            {
                EditorGUILayout.HelpBox("尚未建立 ATEditor 预览配置，可通过上方入口创建。", MessageType.Info);
                return;
            }

            var serialized = new SerializedObject(database);
            var workspaces = serialized.FindProperty("workspaces");
            SerializedProperty match = null;
            for (int i = 0; i < workspaces.arraySize; i++)
            {
                var item = workspaces.GetArrayElementAtIndex(i);
                if (item.FindPropertyRelative("Id").stringValue == context.Workspace.Id) { match = item; break; }
            }

            if (match == null)
            {
                var tipRect = EditorGUILayout.GetControlRect(false, 22f);
                EditorGUI.DrawRect(tipRect, new Color(0.2f, 0.2f, 0.22f, 0.5f));
                GUI.Label(tipRect, "此工作区尚无 ATEditor 预览记录；可通过上方“ATEditor 扩展配置”同步公共工作区。", EditorStyles.miniLabel);
                return;
            }

            EditorGUILayout.BeginVertical(WorkbenchUIStyles.CardBox);
            {
                EditorGUILayout.LabelField("预览角色实体与位置设定", EditorStyles.boldLabel);
                EditorGUILayout.Space(4f);
                EditorGUILayout.PropertyField(match.FindPropertyRelative("PreviewPrefab"), new GUIContent("预览角色模型 Prefab"));
                EditorGUILayout.PropertyField(match.FindPropertyRelative("SpawnPosition"), new GUIContent("生成位置 (Position)"));
                EditorGUILayout.PropertyField(match.FindPropertyRelative("SpawnRotationEuler"), new GUIContent("生成旋转 (Rotation Euler)"));
                serialized.ApplyModifiedProperties();

                EditorGUILayout.Space(4f);
                if (GUILayout.Button("💾 保存预览配置", GUILayout.Width(140f), GUILayout.Height(24f)))
                {
                    AssetDatabase.SaveAssetIfDirty(database);
                    EditorUtility.DisplayDialog("成功", "ATEditor 预览配置已保存！", "确定");
                }
            }
            EditorGUILayout.EndVertical();
        }
    }
}
