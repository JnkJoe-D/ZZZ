using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ATEditor.Editor
{
    public sealed class TimelineSyncWindow : EditorWindow
    {
        private static string DirectorySetting => TimelineSync.DirectorySetting;
        private string loaded;
        public static string SyncDirectory => TimelineSync.ResolveDirectory(DirectorySetting);
        [SerializeField] private ATEditorWindow owner;
        private string directory;
        private string report;
        private Vector2 scroll;

        internal static void Open(ATEditorWindow editor)
        {
            var panel = GetWindow<TimelineSyncWindow>("同步面板");
            panel.owner = editor;
            panel.minSize = new Vector2(440, 300);
            panel.Show();
        }

        private void OnEnable() => loaded = directory = DirectorySetting;
        private void OnFocus() => Repaint();

        internal static void SyncCurrent(ATEditorWindow editor)
        {
            try
            {
                var state = editor.State;
                if (string.IsNullOrEmpty(state?.currentFilePath))
                    throw new InvalidOperationException("请先保存时间轴，再同步到服务端。");
                var db = ATEditorWorkspaceDatabase.Instance;
                var ws = db.GetWorkspaceByAssetPath(state.currentFilePath);
                if (ws == null) throw new InvalidOperationException("当前时间轴没有所属工作区。");
                var pair = TimelineAssetPaths.Pair(db, ws, state.currentFilePath, state.currentTimeline.name);
                string result = TimelineSync.Run(DirectorySetting, new[] { pair.So });
                Debug.Log(result);
                editor.ShowNotification(new GUIContent(TimelineSync.Publisher == null ? "仅导出时间轴 JSON，未接入发布器" : "同步完成，详情见控制台"));
            }
            catch (Exception e) { EditorUtility.DisplayDialog("未完成同步", e.Message, "确定"); }
        }

        private void OnGUI()
        {
            if (loaded != DirectorySetting)
            {
                bool editing = loaded != directory;
                loaded = DirectorySetting;
                if (!editing) directory = loaded;
                report = editing ? "其他入口已修改共享路径。草稿已保留，可撤销编辑载入新目录。" : "共享路径已由其他入口更新，已重新载入。";
                GUI.FocusControl(null);
            }
            scroll = EditorGUILayout.BeginScrollView(scroll);
            EditorGUILayout.LabelField("服务端数据目录", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                directory = EditorGUILayout.TextField(directory);
                if (GUILayout.Button("浏览…", GUILayout.Width(62)))
                {
                    var folder = EditorUtility.OpenFolderPanel("选择服务端数据目录", "", "");
                    if (!string.IsNullOrEmpty(folder)) directory = folder;
                }
                if (GUILayout.Button("恢复默认", GUILayout.Width(84))) directory = "";
                if (GUILayout.Button("撤销编辑", GUILayout.Width(84))) directory = loaded;
            }

            try
            {
                string root = TimelineSync.ResolveDirectory(directory);
                EditorGUILayout.LabelField("留空使用默认目录，相对路径以 Unity 项目为基准。", EditorStyles.miniLabel);
                EditorGUILayout.SelectableLabel(root, EditorStyles.textField, GUILayout.Height(20));
                string path = owner != null ? owner.State?.currentFilePath : null;
                var db = ATEditorWorkspaceDatabase.Instance;
                var ws = string.IsNullOrEmpty(path) ? owner?.State?.ActiveWorkspace : db.GetWorkspaceByAssetPath(path);
                if (ws != null && !string.IsNullOrEmpty(path))
                    EditorGUILayout.LabelField("当前输出  " + TimelineSync.RelativePath(path), EditorStyles.wordWrappedLabel);
                if (GUILayout.Button("保存路径")) SaveDirectory();

                EditorGUILayout.Space(12);
                EditorGUILayout.LabelField("一键导出", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("从已保存的时间轴资产导出，覆盖同路径的 JSON。全部工作区导出会跳过校验失败的时间轴并在控制台列明原因。\n" +
                    (TimelineSync.Publisher?.Description ?? "未接入项目发布器，仅导出时间轴 JSON。"), MessageType.Info);
                if (directory != loaded) EditorGUILayout.HelpBox("路径尚未保存，保存或撤销编辑后再同步。", MessageType.Warning);
                using (new EditorGUI.DisabledScope(directory != loaded))
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(ws == null))
                        if (GUILayout.Button("当前工作区 · " + (ws?.DisplayName ?? "未选择")))
                            Export(TimelineAuthoring.ListAssets(ws.Id));
                    if (GUILayout.Button("全部工作区")) Export(TimelineSync.ListAll(), skipInvalid: true);
                }
            }
            catch (Exception e) when (e is not ExitGUIException)
            {
                EditorGUILayout.HelpBox(e.Message, MessageType.Error);
            }
            if (!string.IsNullOrEmpty(report)) EditorGUILayout.HelpBox(report, MessageType.None);
            EditorGUILayout.EndScrollView();
        }

        private void SaveDirectory()
        {
            TimelineSync.DirectorySetting = directory.Trim();
            loaded = directory = DirectorySetting;
            report = "路径已保存。";
        }

        private void Export(string[] paths, bool skipInvalid = false)
        {
            report = null;
            string result = TimelineSync.Run(DirectorySetting, paths, skipInvalid);
            report = result;
            Debug.Log(result);
        }
    }
}
