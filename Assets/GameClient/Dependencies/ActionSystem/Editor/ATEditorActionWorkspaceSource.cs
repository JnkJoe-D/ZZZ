// 提炼来源：Assets/Editor/ActionTransitionWorkbench/ActionTransitionWorkspaceService.cs。
// 保留工作区/预览对象读取、动作扫描和排序；以时间轴归属替换 ZZZ 角色路径与配表扫描。
using System;
using System.Collections.Generic;
using ATEditor.Editor;
using UnityEditor;

namespace ActionSystem.Editor
{
    public sealed class ATEditorActionWorkspaceSource : IActionWorkspaceSource
    {
        // 仅查看 Inspector 不创建或同步数据库；管理操作仍交给原工作区管理器。
        private static ATEditorWorkspaceDatabase Database =>
            AssetDatabase.LoadAssetAtPath<ATEditorWorkspaceDatabase>(ATEditorWorkspaceDatabase.DefaultAssetPath);

        public IReadOnlyList<ActionWorkspace> GetWorkspaces()
        {
            var result = new List<ActionWorkspace>();
            var database = Database;
            if (database?.Workspaces == null) return result;
            foreach (var workspace in database.Workspaces)
                if (workspace != null) result.Add(ToWorkspace(workspace));
            return result;
        }

        public ActionWorkspace InferWorkspace(ActionConfigAsset action)
        {
            if (action == null || action.Timeline == null) return null;
            var database = Database;
            if (database?.Workspaces == null) return null;
            // 复用现有归属解析，包括历史 Player/Role 路径兼容；不再猜动作资产目录。
            var match = database.GetWorkspaceByAssetPath(AssetDatabase.GetAssetPath(action.Timeline));
            return match == null ? null : ToWorkspace(match);
        }

        public IReadOnlyList<ActionConfigAsset> GetActions(string workspaceId)
        {
            var result = new List<ActionConfigAsset>();
            foreach (string guid in AssetDatabase.FindAssets("t:ActionConfigAsset"))
            {
                var action = AssetDatabase.LoadAssetAtPath<ActionConfigAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (action == null) continue; // 同名旧业务类型不会混入通用动作列表。
                if (workspaceId == null || string.Equals(InferWorkspace(action)?.Id, workspaceId,
                    StringComparison.OrdinalIgnoreCase)) result.Add(action);
            }
            result.Sort((a, b) =>
            {
                int order = string.Compare(a.name, b.name, StringComparison.OrdinalIgnoreCase);
                return order != 0 ? order : string.Compare(AssetDatabase.GetAssetPath(a),
                    AssetDatabase.GetAssetPath(b), StringComparison.OrdinalIgnoreCase);
            });
            return result;
        }

        public void OpenWorkspaceManager() => ATWorkspaceManagerWindow.OpenWindow();

        private static ActionWorkspace ToWorkspace(ATWorkspaceDefinition workspace) =>
            new ActionWorkspace(workspace.Id, workspace.Category, workspace.DisplayName);
    }
}
