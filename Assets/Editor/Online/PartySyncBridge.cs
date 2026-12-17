using System;
using System.Collections.Generic;
using System.Linq;
using ATEditor.Editor;
using UnityEditor;

namespace Game.Editor.Online
{
    // 项目装配层负责连接时间轴服务与战斗数据导出器。各编辑器窗口之间没有引用。
    [InitializeOnLoad]
    internal sealed class PartySyncBridge : ITimelineSyncPublisher, ITimelineSyncDirectory
    {
        private static readonly PartySyncBridge Instance = new();

        static PartySyncBridge() => TimelineSync.Publisher = Instance;

        public string Setting
        {
            get => PartySyncSettings.Setting;
            set => PartySyncSettings.Setting = value;
        }
        public string DefaultDirectory => PartySyncSettings.DefaultDirectory;
        public string Resolve(string input) => PartySyncSettings.Resolve(input);
        public string Description => "与「双端同步」共用路径。同步副本时会同时发布完整联机动作图，运行中的服务需重启才能读取新图。";

        public string Publish(IReadOnlyList<string> paths, Action<string, byte[]> write)
        {
            string report = "";
            string summary = WorldActionGraphExporter.PublishGraph((bytes, timelines) =>
            {
                if (paths.Count > 0)
                {
                    int used = paths.Count(path => timelines.Contains(AssetDatabase.AssetPathToGUID(path)));
                    report = $"所选时间轴中 {used}/{paths.Count} 份被联机动作引用，其余仅导出副本。\n";
                }
                write(PartySyncSettings.GraphFile, bytes);
                report += $"已发布完整动作图，引用 {timelines.Count} 份时间轴。\nSHA256 {WorldActionExporter.Hash(bytes)}";
            });
            return summary + "\n" + report;
        }

        internal static (string id, string name)[] Workspaces() =>
            ATEditorWorkspaceDatabase.Instance.Workspaces.Select(w => (w.Id, w.DisplayName)).ToArray();

        internal static string PublishBoth() => Run(null, false);

        internal static string PublishWorkspace(string id) => Run(WorkspacePaths(id), false);
        internal static string PublishAll() => Run(AllPaths(), true);

        internal static string[] SelectedPaths() => Selection.objects.OfType<ATEditor.ActionTimeline>()
            .Select(asset => AssetDatabase.GetAssetPath(asset)).Distinct().ToArray();

        internal static string PublishSelected(string[] paths) => Run(paths, false);

        internal static string[] WorkspacePaths(string id) => TimelineAuthoring.ListAssets(id);
        internal static string[] AllPaths() => TimelineSync.ListAll();
        internal static string OutputFor(string path) => TimelineSync.RelativePath(path);
        internal static void EnsureReady() => TimelineSync.EnsureReady();

        internal static string[] ResolveTimelines(string[] guids) => guids.Select(id =>
        {
            string path = AssetDatabase.GUIDToAssetPath(id);
            if (string.IsNullOrEmpty(path) || !AssetDatabase.LoadAssetAtPath<ATEditor.ActionTimeline>(path))
                throw new ArgumentException($"无效时间轴 GUID {id}");
            return path;
        }).Distinct().ToArray();

        internal static string Run(string[] paths, bool skipInvalid)
        {
            if (TimelineSync.Publisher != Instance)
                throw new InvalidOperationException("联机发布器未就绪，请检查编辑器扩展注册。");
            return paths == null ? TimelineSync.PublishOnly() :
                TimelineSync.Run(PartySyncSettings.Setting, paths, skipInvalid);
        }
    }
}
