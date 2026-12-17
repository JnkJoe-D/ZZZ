using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Online
{
    internal sealed class PartySyncWindow : EditorWindow
    {
        private string _saved, _draft, _result, _status;
        private string[] _ids = Array.Empty<string>(), _names = Array.Empty<string>();
        [SerializeField] private string _workspace;
        private Vector2 _scroll;
        private MessageType _type;
        private bool _refresh = true, _failed;

        [MenuItem("双端同步/同步面板", priority = 1)]
        private static void Open()
        {
            var window = GetWindow<PartySyncWindow>("双端同步");
            window.minSize = new Vector2(530, 450);
            window.Show();
        }

        private void OnEnable() => _saved = _draft = PartySyncSettings.Setting;
        private void OnFocus() => _refresh = true;
        private void OnProjectChange() => _refresh = true;
        private void OnSelectionChange() => Repaint();

        private static string ServerGraph(string root) =>
            Path.Combine(root, PartySyncSettings.GraphFile);

        private void RefreshStatus()
        {
            var workspaces = PartySyncBridge.Workspaces();
            _ids = workspaces.Select(w => w.id).ToArray();
            _names = workspaces.Select(w => w.name + "  ·  " + w.id).ToArray();
            if (string.IsNullOrEmpty(_workspace)) _workspace = _ids.FirstOrDefault();
            string server = ServerGraph(PartySyncSettings.DirectoryPath);
            const string client = PartySyncSettings.ClientGraph;
            _type = MessageType.Warning;
            _refresh = false;
            if (!File.Exists(client) || !File.Exists(server))
            {
                _status = "尚缺动作图，请同步整图。";
                return;
            }
            string a = WorldActionExporter.Hash(File.ReadAllBytes(client));
            string b = WorldActionExporter.Hash(File.ReadAllBytes(server));
            if (a == b) _type = MessageType.Info;
            _status = (a == b ? "磁盘文件一致" : "磁盘文件不同") +
                $"    客户端 {a.Substring(0, 12)}    服务端 {b.Substring(0, 12)}";
        }

        private void OnGUI()
        {
            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            try
            {
                if (_saved != PartySyncSettings.Setting)
                {
                    bool editing = _saved != _draft;
                    _saved = PartySyncSettings.Setting;
                    if (!editing) _draft = _saved;
                    _refresh = true;
                    _failed = false;
                    _result = editing ? "其他入口已修改目录。已保留草稿，点撤销编辑可采用新目录。" : "其他入口已保存共享目录，已重新载入。";
                    GUI.FocusControl(null);
                }
                DrawPath();
                if (_refresh)
                {
                    _status = "无法读取磁盘状态，请检查目录并刷新。";
                    RefreshStatus();
                }
                EditorGUILayout.HelpBox(_status, _type);
                using (new EditorGUI.DisabledScope(_saved != _draft || EditorApplication.isPlayingOrWillChangePlaymode ||
                    EditorApplication.isCompiling || EditorApplication.isUpdating))
                {
                    EditorGUILayout.Space(8);
                    EditorGUILayout.LabelField("联机战斗数据", EditorStyles.boldLabel);
                    EditorGUILayout.HelpBox("动作与路由集、窗口与根运动、输入语义、角色和队伍、怪物与场地、命中效果、技能与 Buff 共用一张图。\n先保存源资产。改 Excel 后先用 Luban 生成配置。发布会包含其他已改动的联机内容，不会生成时间轴副本。", MessageType.Info);
                    if (GUILayout.Button("同步完整动作图到双端", GUILayout.Height(32)))
                        Publish(PartySyncBridge.PublishBoth);

                    EditorGUILayout.Space(12);
                    EditorGUILayout.LabelField("时间轴 JSON 副本 + 完整动作图", EditorStyles.boldLabel);
                    EditorGUILayout.LabelField("工作区仅限制副本范围。全部工作区会跳过无效副本，详情见 Console。", EditorStyles.wordWrappedLabel);
                    int index = Array.IndexOf(_ids, _workspace);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        int next = EditorGUILayout.Popup(index, _names);
                        if (next >= 0 && next < _ids.Length) _workspace = _ids[next];
                        using (new EditorGUI.DisabledScope(next < 0 || next >= _ids.Length))
                            if (GUILayout.Button("同步此工作区", GUILayout.Width(126)))
                                Publish(() => PartySyncBridge.PublishWorkspace(_workspace));
                    }
                    var paths = PartySyncBridge.SelectedPaths();
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        using (new EditorGUI.DisabledScope(paths.Length == 0))
                            if (GUILayout.Button($"同步 Project 选中的时间轴 ({paths.Length})"))
                                Publish(() => PartySyncBridge.PublishSelected(paths));
                        if (GUILayout.Button("同步全部工作区及整图")) Publish(PartySyncBridge.PublishAll);
                    }
                }
                EditorGUILayout.Space(8);
                EditorGUILayout.HelpBox("哈希仅比较磁盘文件。新图需在「服务器管理」重启服务后生效，旧 Player 需更新。此处不执行打包、重启、配表生成或协议部署。", MessageType.None);
            }
            catch (Exception e) when (e is not ExitGUIException)
            {
                _failed = true;
                _result = e.Message;
            }
            finally { EditorGUILayout.EndScrollView(); }
            if (!string.IsNullOrEmpty(_result))
                EditorGUILayout.HelpBox(_result, _failed ? MessageType.Error : MessageType.Info);
        }

        private void DrawPath()
        {
            EditorGUILayout.LabelField("服务端数据目录 · 与时间轴和本机服务共享", EditorStyles.boldLabel);
            using (new EditorGUILayout.HorizontalScope())
            {
                _draft = EditorGUILayout.TextField(_draft);
                if (GUILayout.Button("浏览", GUILayout.Width(52)))
                {
                    string path = EditorUtility.OpenFolderPanel("选择服务端数据目录", "", "");
                    if (!string.IsNullOrEmpty(path)) _draft = path;
                }
                if (GUILayout.Button("恢复默认", GUILayout.Width(78))) _draft = "";
                if (GUILayout.Button("撤销编辑", GUILayout.Width(76))) _draft = _saved;
            }
            EditorGUILayout.LabelField("留空沿用环境变量或项目默认目录。相对路径从 Unity 项目根目录计算。", EditorStyles.miniLabel);
            string pathPreview = ServerGraph(PartySyncSettings.Resolve(_draft));
            EditorGUILayout.LabelField("客户端", PartySyncSettings.ClientGraph);
            EditorGUILayout.SelectableLabel(pathPreview, EditorStyles.textField, GUILayout.Height(20));
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("保存共享路径"))
                {
                    PartySyncSettings.Setting = _draft;
                    _saved = _draft = PartySyncSettings.Setting;
                    _refresh = true;
                    _failed = false;
                    _result = "路径已保存。";
                }
                if (GUILayout.Button("刷新工作区及哈希")) _refresh = true;
            }
            if (_draft != _saved) EditorGUILayout.HelpBox("当前为路径预览，保存后才能同步。下方哈希对应已保存路径。", MessageType.Warning);
        }

        private void Publish(Func<string> publish)
        {
            _refresh = true;
            _result = publish();
            _failed = false;
            Debug.Log(_result);
        }
    }
}
