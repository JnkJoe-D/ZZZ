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
        public static WorkspaceCatalog Load()
        {
            if (!File.Exists(FilePath)) return new WorkspaceCatalog();
            var catalog = JsonUtility.FromJson<WorkspaceCatalog>(File.ReadAllText(FilePath, new UTF8Encoding(false, true)));
            if (catalog == null) throw new InvalidDataException($"无法读取工作区：{FilePath}");
            catalog.Normalize();
            return catalog;
        }
        public static void Save(WorkspaceCatalog catalog)
        {
            catalog.Normalize();
            string path = Path.GetFullPath(FilePath);
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonUtility.ToJson(catalog, true), new UTF8Encoding(false));
            if (File.Exists(path)) File.Replace(temporary, path, null);
            else File.Move(temporary, path);
            Changed?.Invoke();
        }
    }
}
