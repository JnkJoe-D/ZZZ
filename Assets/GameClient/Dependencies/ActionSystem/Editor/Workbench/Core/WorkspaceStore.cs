using System;
using System.IO;
using System.Text;
using UnityEngine;

namespace ActionSystem.Editor.Workbench
{
    /// <summary>仅保存公共身份；模块配置单独存储，通过 WorkspaceId 关联。</summary>
    public static class WorkspaceStore
    {
        private static string _filePath = "ProjectSettings/Workbench/Workspaces.json";
        public static string FilePath
        {
            get => _filePath;
            set
            {
                if (string.Equals(_filePath, value, StringComparison.Ordinal)) return;
                _filePath = value;
                Changed?.Invoke();
            }
        }
        public static event Action Changed;
        public static WorkspaceCatalog Load() => Load(FilePath);

        public static WorkspaceCatalog Load(string path)
        {
            string fullPath = Path.GetFullPath(path);
            string text = File.Exists(fullPath) ? File.ReadAllText(fullPath, new UTF8Encoding(false, true)) : null;
            var catalog = text == null ? new WorkspaceCatalog() : JsonUtility.FromJson<WorkspaceCatalog>(text);
            if (catalog == null) throw new InvalidDataException($"无法读取工作区：{path}");
            catalog.SourcePath = fullPath;
            catalog.SourceText = text;
            catalog.Normalize();
            return catalog;
        }

        public static void Save(WorkspaceCatalog catalog) => Save(catalog, FilePath);

        public static void Save(WorkspaceCatalog catalog, string filePath)
        {
            catalog.Normalize();
            string path = Path.GetFullPath(filePath);
            string current = File.Exists(path) ? File.ReadAllText(path, new UTF8Encoding(false, true)) : null;
            if (catalog.SourcePath != null && (catalog.SourcePath != path || catalog.SourceText != current))
                throw new InvalidOperationException("工作区配置已由其他编辑器修改，请刷新后再保存。");
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            string backup = temporary + ".backup";
            string text = JsonUtility.ToJson(catalog, true);
            File.WriteAllText(temporary, text, new UTF8Encoding(false));
            if (current != null)
            {
                File.Replace(temporary, path, backup, true);
                File.Delete(backup);
            }
            else File.Move(temporary, path);
            catalog.SourcePath = path;
            catalog.SourceText = text;
            Changed?.Invoke();
        }
    }
}
