using System;
using static Game.Editor.Online.LocalServerService;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Online
{
    // 仅供 NetworkActionWorld 本机联调。进程所有权由独立启动器维护，切换 Play 和脚本重载不会停服。
    public sealed class LocalServerWindow : EditorWindow
    {
        private const string Menu = "服务器管理/";
        private Settings settings;
        private State state;
        private bool alive;
        private string graphHash;
        private string graphPath;
        private DateTime graphModified;
        private string error;
        private Vector2 scroll;
        private static string lastFailure;
        private double nextUpdate;
        [MenuItem(Menu + "管理面板", false, 1)]
        private static void Open()
        {
            var panel = GetWindow<LocalServerWindow>("服务器管理");
            panel.minSize = new Vector2(590, 440);
            panel.Show();
        }

        [MenuItem(Menu + "启动服务器", false, 12)]
        private static void StartServer() => Run(true, false);

        [MenuItem(Menu + "重启服务器", false, 13)]
        private static void RestartServer() => Run(true, true);

        [MenuItem(Menu + "停止服务器", false, 14)]
        private static void StopServer() => Run(false, true);

        [MenuItem(Menu + "重新编译服务器", false, 15)]
        private static void RebuildServer()
        {
            if (Pending != null) { Open(); return; }
            try
            {
                if (!File.Exists(SettingsFile)) throw new IOException("请先在管理面板保存服务端 DLL 路径。");
                var project = ProjectFor(ReadSettings());
                bool running = ReadState()?.Alive == true;
                if (running && !EditorUtility.DisplayDialog("重新编译服务器",
                    "当前服务正在运行。继续将断开客户端，停止服务与本机数据库，重新编译成功后自动启动。编译失败会保持停服。\n\n" + project,
                    "停服并重新编译", "取消")) return;
                lastFailure = null;
                LocalServerService.Run(running, running, failure =>
                {
                    if (failure != null) ShowFailure("重新编译服务器", failure);
                    else EditorUtility.DisplayDialog("重新编译完成",
                        running ? "MServer.Online 已重新编译并恢复运行。" : "MServer.Online 已重新编译，服务器保持停止。", "确定");
                }, true);
            }
            catch (Exception e) { ShowFailure("重新编译服务器", e.Message); }
            Open();
        }

        private static void ShowFailure(string operation, string details)
        {
            lastFailure = details;
            var message = details.Length > 1200 ? details.Substring(0, 1200) + "\n…可复制完整详情。" : details;
            var choice = EditorUtility.DisplayDialogComplex(operation + "失败", message,
                "确定", "打开日志目录", "复制详情");
            if (choice == 1) Logs();
            if (choice == 2) EditorGUIUtility.systemCopyBuffer = details;
        }

        [MenuItem(Menu + "打开日志目录", false, 25)]
        private static void Logs()
        {
            try
            {
                Directory.CreateDirectory(Work);
                EditorUtility.OpenWithDefaultApp(Work);
            }
            catch (Exception e)
            {
                EditorUtility.DisplayDialog("无法打开日志目录", $"{Work}\n请检查目录权限。\n{e.Message}", "确定");
            }
        }

        private static void Run(bool start, bool stop)
        {
            if (Pending != null) { Open(); return; }
            if (stop && EditorApplication.isPlaying &&
                !EditorUtility.DisplayDialog("本机联调", "停止服务器会断开当前游戏连接。", "继续", "取消")) return;
            lastFailure = null;
            LocalServerService.Run(start, stop, failure =>
            {
                if (failure != null) ShowFailure(start ? (stop ? "重启服务器" : "启动服务器") : "停止服务器", failure);
            });
            Open();
        }

        private void OnEnable()
        {
            try { settings = ReadSettings(); }
            catch (Exception e)
            {
                settings = new Settings();
                lastFailure = $"无法读取本机配置，请检查 JSON 格式后重新保存。\n{SettingsFile}\n{e.Message}";
            }
            Refresh();
        }

        private void OnInspectorUpdate()
        {
            if (EditorApplication.timeSinceStartup >= nextUpdate) Refresh();
        }

        private void Refresh()
        {
            nextUpdate = EditorApplication.timeSinceStartup + 1;
            error = null;
            try
            {
                state = ReadState();
                alive = state?.Alive == true;
                var path = SyncData;
                var modified = File.GetLastWriteTimeUtc(Path.Combine(path, Graph));
                if (graphPath != path || graphModified != modified)
                {
                    graphHash = File.Exists(Path.Combine(path, Graph)) ? Hash(path) : null;
                    graphModified = modified;
                    graphPath = path;
                }
            }
            catch (Exception e) { error = "读取服务器状态或动作图失败。\n" + e.Message; }
            Repaint();
        }

        private void OnGUI()
        {
            using var view = new EditorGUILayout.ScrollViewScope(scroll);
            scroll = view.scrollPosition;
            EditorGUILayout.LabelField("NetworkActionWorld    ·    本机联调", EditorStyles.boldLabel);
            var status = alive ? state.message : state?.phase == "error" ? state.message : "已停止";
            EditorGUILayout.HelpBox((Pending ?? status) + "    TCP 33373    KCP 33374",
                !alive && state?.phase == "error" ? MessageType.Error : MessageType.Info);
            if (alive)
            {
                EditorGUILayout.LabelField("服务进程", state.serverPid > 0 ? state.serverPid.ToString() : "准备中");
                EditorGUILayout.LabelField("运行目录  " + state.actions, EditorStyles.wordWrappedLabel);
            }
            using (new EditorGUI.DisabledScope(Pending != null))
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUI.DisabledScope(alive))
                    if (GUILayout.Button("启动服务器")) StartServer();
                using (new EditorGUI.DisabledScope(!alive))
                {
                    if (GUILayout.Button("重启服务器")) RestartServer();
                    if (GUILayout.Button("停止服务器")) StopServer();
                }
                if (GUILayout.Button("重新编译服务器")) RebuildServer();
                if (GUILayout.Button("打开日志目录")) Logs();
            }
            EditorGUILayout.Space(10);
            if (lastFailure != null)
            {
                EditorGUILayout.HelpBox(lastFailure, MessageType.Error);
                if (GUILayout.Button("复制错误详情")) EditorGUIUtility.systemCopyBuffer = lastFailure;
            }
            EditorGUILayout.LabelField("动作图    ·    跟随双端同步共享配置", EditorStyles.boldLabel);
            if (error != null) EditorGUILayout.HelpBox(error, MessageType.Error);
            else
            {
                EditorGUILayout.SelectableLabel(graphPath, EditorStyles.textField, GUILayout.Height(20));
                if (graphHash == null) EditorGUILayout.HelpBox("请先在「双端同步」发布整图。", MessageType.Warning);
                else if (alive && state.phase == "running" && !string.Equals(state.hash, graphHash, StringComparison.OrdinalIgnoreCase))
                    EditorGUILayout.HelpBox("已同步新的动作图，请重启服务器后再进入游戏。", MessageType.Warning);
                else EditorGUILayout.LabelField("SHA256", graphHash.Substring(0, 16) + "…");
            }
            EditorGUILayout.Space(10);
            EditorGUILayout.LabelField("本机配置    ·    保存后下次启动生效", EditorStyles.boldLabel);
            using var configLock = new EditorGUI.DisabledScope(Pending != null);
            Field("服务端 DLL", ref settings.server, "dll");
            EditorGUILayout.LabelField("编译使用已保存 DLL 对应的 MServer.Online.csproj（Release / net10.0）。", EditorStyles.wordWrappedLabel);
            Field("MySQL 程序", ref settings.mysql, "exe");
            Field("MySQL 数据目录", ref settings.data, null);
            if (GUILayout.Button("保存本机配置"))
            {
                try
                {
                    Validate(settings, true);
                    Directory.CreateDirectory(Path.GetDirectoryName(SettingsFile));
                    File.WriteAllText(SettingsFile, JsonUtility.ToJson(settings, true), Utf8);
                    lastFailure = null;
                    ShowNotification(new GUIContent("配置已保存"));
                }
                catch (Exception e) { ShowFailure("保存本机配置", e.Message); }
            }
        }

        private static void Field(string label, ref string path, string extension)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            path = EditorGUILayout.TextField(label, path);
            if (!GUILayout.Button("浏览…", GUILayout.Width(60))) return;
            var selected = extension == null ? EditorUtility.OpenFolderPanel(label, "", "") :
                EditorUtility.OpenFilePanel(label, "", extension);
            if (!string.IsNullOrEmpty(selected)) path = selected;
        }
    }
}
