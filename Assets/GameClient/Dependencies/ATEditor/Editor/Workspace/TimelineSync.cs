using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ATEditor.Editor
{
    // 宿主可在同一次同步中追加联机数据，ATEditor 不识别具体游戏的协议或服务端目录。
    public interface ITimelineSyncPublisher
    {
        string DefaultDirectory { get; }
        string Description { get; }
        string Publish(IReadOnlyList<string> assetPaths, Action<string, byte[]> write);
    }

    // 可选宿主配置。独立安装 ATEditor 时仍使用本机项目设置。
    public interface ITimelineSyncDirectory
    {
        string Setting { get; set; }
        string Resolve(string input);
    }

    public static class TimelineSync
    {
        public static ITimelineSyncPublisher Publisher { get; set; }

        private static string Key => "ATEditor.SyncDirectory." + Application.dataPath;
        internal static string DirectorySetting
        {
            get => Publisher is ITimelineSyncDirectory shared ? shared.Setting : EditorPrefs.GetString(Key, "");
            set
            {
                if (Publisher is ITimelineSyncDirectory shared) shared.Setting = value;
                else EditorPrefs.SetString(Key, value.Trim());
            }
        }

        internal static string ResolveDirectory(string input)
        {
            if (Publisher is ITimelineSyncDirectory shared) return shared.Resolve(input);
            if (string.IsNullOrWhiteSpace(input))
                input = Publisher?.DefaultDirectory ?? "Build/Server/Timelines";
            var project = Path.GetDirectoryName(Application.dataPath);
            string root = Path.GetFullPath(Path.Combine(project, input.Trim()));
            if (File.Exists(root) || string.Equals(Path.GetPathRoot(root), root, StringComparison.OrdinalIgnoreCase))
                throw new IOException("请指定服务端数据目录，不能使用文件或磁盘根目录。");
            return root;
        }

        public static string RelativePath(string assetPath)
        {
            var db = ATEditorWorkspaceDatabase.Instance;
            var owner = db.GetWorkspaceByAssetPath(assetPath) ??
                throw new InvalidDataException($"时间轴不属于唯一的工作区。{assetPath}");
            string folder = string.IsNullOrWhiteSpace(owner.FolderName) ? owner.Id : owner.FolderName;
            var pair = TimelineAssetPaths.Pair(db, owner, assetPath, Path.GetFileNameWithoutExtension(assetPath));
            string jsonRoot = db.GetWorkspaceJsonDirectory(owner).TrimEnd('/', '\\');
            if (!pair.Json.StartsWith(jsonRoot + "/", StringComparison.OrdinalIgnoreCase))
                throw new InvalidDataException($"无法确定工作区相对路径。{assetPath}");
            string relative = folder.Replace('\\', '/') + pair.Json.Substring(jsonRoot.Length);
            if (!TimelineAssetPaths.IsValidRelativeFolder(relative))
                throw new InvalidDataException($"工作区输出路径无效。{relative}");
            return relative;
        }

        public static string[] ListAll()
        {
            return ATEditorWorkspaceDatabase.Instance.Workspaces
                .SelectMany(ws => TimelineAuthoring.ListAssets(ws.Id)).ToArray();
        }

        public static void EnsureReady()
        {
            foreach (var editor in Resources.FindObjectsOfTypeAll<ATEditorWindow>())
                if (editor.HasUnsavedChanges())
                    throw new InvalidOperationException("ATEditor 有未保存的时间轴。请先保存或关闭，再同步。");
            if (EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.isCompiling)
                throw new InvalidOperationException("请在编辑模式并等待编译完成后同步。");
        }

        // 仅发布宿主数据，复用同一套目录检查与失败回滚，无需选择占位时间轴。
        public static string PublishOnly()
        {
            EnsureReady();
            var publisher = Publisher ?? throw new InvalidOperationException("未接入项目发布器。");
            string root = ResolveDirectory(DirectorySetting);
            using var batch = new OutputBatch(root);
            string report = publisher.Publish(Array.Empty<string>(), batch.Write);
            batch.Complete();
            return root + "\n" + report;
        }

        public static string Run(string directory, IReadOnlyList<string> paths, bool skipInvalid = false)
        {
            EnsureReady();
            if (paths.Count == 0) throw new InvalidOperationException("没有可同步的时间轴资产。");
            string root = ResolveDirectory(directory);
            var exported = new List<string>();
            var skipped = new List<string>();
            using var batch = new OutputBatch(root);
            foreach (string path in paths)
            {
                var timeline = AssetDatabase.LoadAssetAtPath<ActionTimeline>(path);
                if (timeline == null || EditorUtility.IsDirty(timeline))
                    throw new InvalidDataException($"找不到时间轴或存在未保存的改动。{path}");
                // 刷新资源 GUID 会改写片段字段，只在副本上序列化。
                var copy = UnityEngine.Object.Instantiate(timeline);
                try
                {
                    copy.name = timeline.name;
                    try
                    {
                        // 旧工作区可能包含已移除类型的托管引用。禁止以缺轨副本覆盖原有文件。
                        if (UnityEditor.SerializationUtility.HasManagedReferencesWithMissingTypes(timeline) ||
                            copy.Groups.Any(group => group?.tracks == null ||
                                group.tracks.Any(track => track?.clips == null || track.clips.Any(clip => clip == null))))
                            throw new InvalidDataException($"时间轴含缺失的轨道、片段或序列化类型。{path}");
                        TimelineAuthoring.Validate(copy);
                    }
                    catch (InvalidDataException error) when (skipInvalid)
                    {
                        skipped.Add($"{path}  {error.Message}");
                        continue;
                    }
                    SerializationUtility.ExportToJson(copy, batch.Stage(RelativePath(path)));
                    exported.Add(path);
                }
                finally { UnityEngine.Object.DestroyImmediate(copy); }
            }

            if (skipped.Count > 0)
                Debug.LogWarning($"以下 {skipped.Count} 份时间轴校验失败，未覆盖其 JSON。\n" + string.Join("\n", skipped));
            if (exported.Count == 0) throw new InvalidDataException("没有通过校验的时间轴，详情见控制台。");
            batch.Commit();
            string result = Publisher == null ? "未接入项目发布器，仅导出时间轴 JSON。" :
                Publisher.Publish(exported, batch.Write);
            batch.Complete();
            string warning = skipped.Count == 0 ? "" : $"，跳过 {skipped.Count} 份（详情见控制台）";
            return $"已导出 {exported.Count} 份时间轴{warning}\n{root}\n{result}";
        }

        // 先在目标文件旁写临时文件。任何一项失败时按反序恢复本次已替换的文件。
        private sealed class OutputBatch : IDisposable
        {
            private readonly string root;
            private readonly string suffix = "." + Guid.NewGuid().ToString("N") + ".tmp";
            private readonly HashSet<string> targets = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            private readonly List<string> committed = new List<string>();
            private bool complete;

            internal OutputBatch(string root) => this.root = root;

            internal string Stage(string relative)
            {
                if (!TimelineAssetPaths.IsValidRelativeFolder(relative))
                    throw new IOException($"非法同步路径。{relative}");
                string target = Path.GetFullPath(Path.Combine(root, relative));
                if (!targets.Add(target)) throw new IOException($"多个输出使用了同一路径。{target}");
                Directory.CreateDirectory(Path.GetDirectoryName(target));
                return target + suffix;
            }

            internal void Commit()
            {
                foreach (string target in targets) Replace(target);
            }

            internal void Write(string relative, byte[] bytes)
            {
                string temp = Stage(relative);
                File.WriteAllBytes(temp, bytes);
                Replace(temp.Substring(0, temp.Length - suffix.Length));
            }

            private void Replace(string target)
            {
                if (File.Exists(target)) File.Replace(target + suffix, target, target + suffix + ".bak");
                else File.Move(target + suffix, target);
                committed.Add(target);
            }

            internal void Complete() => complete = true;

            public void Dispose()
            {
                foreach (string target in targets)
                    if (File.Exists(target + suffix)) File.Delete(target + suffix);
                for (int i = committed.Count - 1; i >= 0; i--)
                {
                    string target = committed[i];
                    string backup = target + suffix + ".bak";
                    if (complete) File.Delete(backup);
                    else if (File.Exists(backup)) File.Replace(backup, target, null);
                    else File.Delete(target);
                }
            }
        }
    }
}
