using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace ATEditor.Editor
{
    internal static class TimelineAssetPaths
    {
        private const StringComparison PathComparison = StringComparison.OrdinalIgnoreCase;

        internal static bool IsValidRelativeFolder(string path) => !string.IsNullOrWhiteSpace(path) &&
            Array.TrueForAll(path.Replace('\\', '/').Trim().Split('/'), segment =>
                !string.IsNullOrWhiteSpace(segment) && segment != "." && segment != ".." &&
                segment.IndexOfAny(Path.GetInvalidFileNameChars()) < 0);

        internal static bool TryProjectPath(string path, out string projectPath)
        {
            projectPath = null;
            if (string.IsNullOrWhiteSpace(path)) return false;
            path = path.Trim().Replace('\\', '/').TrimEnd('/');
            string assets = Application.dataPath.Replace('\\', '/');
            if (string.Equals(path, assets, PathComparison) || path.StartsWith(assets + "/", PathComparison))
                path = "Assets" + path.Substring(assets.Length);
            if (!(path == "Assets" || path.StartsWith("Assets/", StringComparison.Ordinal)) || !IsValidRelativeFolder(path))
                return false;
            projectPath = path;
            return true;
        }

        internal static string DirectoryFor(string root, string folder, string directoryOverride)
        {
            if (!string.IsNullOrWhiteSpace(directoryOverride)) return directoryOverride;
            if (string.IsNullOrWhiteSpace(folder)) return root;
            folder = folder.Trim().Replace('\\', '/').Trim('/');
            string primary = $"{root}/{folder}";
            string legacy = LegacyDirectory(root, folder);
            return !Directory.Exists(primary) && Directory.Exists(legacy) ? legacy : primary;
        }

        private static string LegacyDirectory(string root, string folder)
        {
            if (folder.StartsWith("Role/", PathComparison)) return $"{root}/Player/{folder.Substring(5)}";
            if (folder.StartsWith("Player/", PathComparison)) return $"{root}/Role/{folder.Substring(7)}";
            return null;
        }

        internal static ATWorkspaceDefinition FindWorkspace(ATEditorWorkspaceDatabase database, string path)
        {
            if (!TryProjectPath(path, out var projectPath)) return null;
            bool json = projectPath.EndsWith(".json", PathComparison);
            int bestLength = 0;
            ATWorkspaceDefinition result = null;
            foreach (var workspace in database.Workspaces)
            {
                string directory = json ? database.GetWorkspaceJsonDirectory(workspace) : database.GetWorkspaceAssetDirectory(workspace);
                if (!TryRelative(directory, projectPath, out _) && !TryLegacy(database, workspace, projectPath, json, out directory))
                    continue;
                if (directory.Length < bestLength) continue;
                result = directory.Length == bestLength ? null : workspace;
                bestLength = directory.Length;
            }
            return result;
        }

        internal static bool ValidateDirectories(ATEditorWorkspaceDatabase database, ATWorkspaceDefinition current, out string error)
        {
            error = null;
            foreach (bool json in new[] { false, true })
            {
                string overridePath = json ? current.JsonDirectory : current.SoDirectory;
                if (!string.IsNullOrWhiteSpace(overridePath) && (!TryProjectPath(overridePath, out overridePath) || overridePath == "Assets"))
                {
                    error = "时间轴目录必须位于项目的 Assets 下，不能使用父目录跳转。";
                    return false;
                }
                if (json) current.JsonDirectory = overridePath;
                else current.SoDirectory = overridePath;
                string directory = json ? database.GetWorkspaceJsonDirectory(current) : database.GetWorkspaceAssetDirectory(current);
                foreach (var other in database.Workspaces)
                {
                    if (string.Equals(current.Id, other.Id, PathComparison)) continue;
                    string otherDirectory = json ? database.GetWorkspaceJsonDirectory(other) : database.GetWorkspaceAssetDirectory(other);
                    if (!Overlaps(directory, otherDirectory)) continue;
                    error = $"时间轴目录与工作区 {other.DisplayName} 重叠：{otherDirectory}。";
                    return false;
                }
            }
            return true;
        }

        private static bool Overlaps(string first, string second) => string.Equals(first, second, PathComparison) ||
            TryRelative(first, second, out _) || TryRelative(second, first, out _);

        private static bool TryRelative(string directory, string path, out string relative)
        {
            relative = null;
            if (string.IsNullOrEmpty(directory) || !path.StartsWith(directory.TrimEnd('/') + "/", PathComparison)) return false;
            relative = path.Substring(directory.TrimEnd('/').Length + 1);
            return true;
        }

        private static bool TryLegacy(ATEditorWorkspaceDatabase database, ATWorkspaceDefinition workspace, string path,
            bool json, out string directory)
        {
            directory = null;
            if (!string.IsNullOrWhiteSpace(json ? workspace.JsonDirectory : workspace.SoDirectory) ||
                string.IsNullOrWhiteSpace(workspace.FolderName)) return false;
            directory = LegacyDirectory(json ? database.JsonRootDirectory : database.SoRootDirectory, workspace.FolderName);
            return TryRelative(directory, path, out _);
        }

        // 已打开的资产始终在原路径保存；另一格式保留相对于工作区的子目录。
        internal static (string So, string Json) Pair(ATEditorWorkspaceDatabase database,
            ATWorkspaceDefinition workspace, string selectedPath, string name)
        {
            string so = database.GetWorkspaceAssetDirectory(workspace);
            string json = database.GetWorkspaceJsonDirectory(workspace);
            if (string.IsNullOrEmpty(selectedPath)) return ($"{so}/{name}.asset", $"{json}/{name}.json");
            string path = TryProjectPath(selectedPath, out var normalized) ? normalized : selectedPath.Replace('\\', '/');
            bool isJson = path.EndsWith(".json", PathComparison);
            string relative;
            if (!TryRelative(isJson ? json : so, path, out relative) &&
                (workspace == null || !TryLegacy(database, workspace, path, isJson, out var legacy) || !TryRelative(legacy, path, out relative)))
                relative = Path.GetFileName(path);
            string stem = relative.Substring(0, relative.Length - Path.GetExtension(relative).Length);
            return isJson ? ($"{so}/{stem}.asset", path) : (path, $"{json}/{stem}.json");
        }

        internal static void EnsureAssetFolder(string path)
        {
            if (!TryProjectPath(path, out var folder)) throw new ArgumentException($"无效的项目资产目录：{path}");
            if (AssetDatabase.IsValidFolder(folder)) return;
            string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
            EnsureAssetFolder(parent);
            var guid = AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
            if (AssetDatabase.GUIDToAssetPath(guid) != folder) throw new IOException($"创建目录失败：{folder}");
        }
    }
}
