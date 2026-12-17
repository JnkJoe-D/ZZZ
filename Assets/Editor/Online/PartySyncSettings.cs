using System;
using System.IO;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Online
{
    // 复用原有本机项目键。工作区只决定时间轴副本的相对路径，不另存服务器根目录。
    internal static class PartySyncSettings
    {
        internal const string GraphFile = "world-action-graph.json";
        internal const string ClientDirectory = "Assets/Configs/Online/ActionWorld";
        internal const string ClientGraph = ClientDirectory + "/" + GraphFile;
        private static string Key => "ATEditor.SyncDirectory." + Application.dataPath;
        internal static string DefaultDirectory
        {
            get
            {
                var path = Environment.GetEnvironmentVariable("MSERVER_ONLINE_ACTION_DATA");
                return string.IsNullOrWhiteSpace(path) ? "Build/Server/ActionWorld" : path;
            }
        }

        internal static string Setting
        {
            get => EditorPrefs.GetString(Key, "");
            set
            {
                Resolve(value);
                EditorPrefs.SetString(Key, value.Trim());
            }
        }

        internal static string DirectoryPath => Resolve(Setting);

        internal static string Resolve(string input)
        {
            var project = Path.GetDirectoryName(Application.dataPath);
            string path = string.IsNullOrWhiteSpace(input) ? DefaultDirectory : input;
            string root = Path.GetFullPath(Path.Combine(project, path.Trim()));
            string folder = root.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (File.Exists(folder) || string.Equals(folder, Path.GetPathRoot(root).TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar), StringComparison.OrdinalIgnoreCase))
                throw new IOException("请选择数据目录，不能使用文件或磁盘根目录。");
            string client = Path.GetDirectoryName(Path.GetFullPath(Path.Combine(project, ClientGraph)));
            if (string.Equals(client, folder, StringComparison.OrdinalIgnoreCase))
                throw new IOException("服务端目录不能与客户端动作图目录相同。");
            return folder;
        }
    }
}
