using System;
using System.Collections.Generic;
using System.Linq;
using ActionSystem.Editor.Workbench;
using UnityEditor;

namespace ActionSystem.Editor
{
    /// <summary>公共身份来自工作台，动作归属来自 ActionSystem 扩展的目录配置。</summary>
    public sealed class WorkbenchActionWorkspaceSource : IActionWorkspaceSource
    {
        public IReadOnlyList<ActionWorkspace> GetWorkspaces() => WorkspaceStore.Load().Workspaces
            .Where(workspace => workspace != null).Select(ToActionWorkspace).ToList();

        public ActionWorkspace InferWorkspace(ActionConfigAsset action)
        {
            if (action == null) return null;
            string path = AssetDatabase.GetAssetPath(action);
            var match = WorkspaceStore.Load().Workspaces.Where(workspace => workspace != null)
                .Select(workspace => new { Workspace = workspace, Directory =
                    ActionWorkbenchSettings.instance.ResolveEffective(workspace).ActionDirectory?.Replace('\\', '/').TrimEnd('/') })
                .Where(item => !string.IsNullOrEmpty(item.Directory) && path.StartsWith(item.Directory + "/", StringComparison.OrdinalIgnoreCase))
                .OrderByDescending(item => item.Directory.Length).FirstOrDefault();
            return match == null ? null : ToActionWorkspace(match.Workspace);
        }

        public IReadOnlyList<ActionConfigAsset> GetActions(string workspaceId)
        {
            string targetDir = null;
            string[] folders = null;
            if (workspaceId != null)
            {
                var workspace = WorkspaceStore.Load().Workspaces.FirstOrDefault(item => item.Id == workspaceId);
                targetDir = ActionWorkbenchSettings.instance.ResolveEffective(workspace).ActionDirectory?.Replace('\\', '/').TrimEnd('/');
                if (string.IsNullOrEmpty(targetDir) || !AssetDatabase.IsValidFolder(targetDir)) return Array.Empty<ActionConfigAsset>();
                folders = new[] { targetDir };
            }

            var resultDict = new Dictionary<string, ActionConfigAsset>(StringComparer.OrdinalIgnoreCase);

            // 1. 通过 AssetDatabase 索引查询
            var guids = folders != null ? AssetDatabase.FindAssets("t:ActionConfigAsset", folders) : AssetDatabase.FindAssets("t:ActionConfigAsset");
            foreach (var guid in guids)
            {
                string path = AssetDatabase.GUIDToAssetPath(guid);
                var action = AssetDatabase.LoadAssetAtPath<ActionConfigAsset>(path);
                if (action != null) resultDict[path] = action;
            }

            // 2. 双重保底：如果指定了目录且目录存在，直接进行文件扫描补充（彻底防止 Unity 异步索引延迟导致刚创建的资产扫不到）
            if (!string.IsNullOrEmpty(targetDir) && System.IO.Directory.Exists(targetDir))
            {
                var files = System.IO.Directory.GetFiles(targetDir, "*.asset", System.IO.SearchOption.AllDirectories);
                foreach (var file in files)
                {
                    string path = file.Replace('\\', '/');
                    if (resultDict.ContainsKey(path)) continue;
                    var action = AssetDatabase.LoadAssetAtPath<ActionConfigAsset>(path);
                    if (action != null) resultDict[path] = action;
                }
            }

            return resultDict.Values.OrderBy(action => action.name).ThenBy(AssetDatabase.GetAssetPath).ToList();
        }

        public void OpenWorkspaceManager() => WorkbenchWindow.Open(pageId: "workspace.settings");
        private static ActionWorkspace ToActionWorkspace(WorkspaceDefinition workspace) =>
            new ActionWorkspace(workspace.Id, workspace.Category, workspace.DisplayName);
    }
}
