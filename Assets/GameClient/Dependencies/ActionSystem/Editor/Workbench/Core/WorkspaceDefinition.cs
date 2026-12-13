// 提炼来源：Assets/Editor/Workspace/SharedWorkspaceDefinition.cs、SharedWorkspaceData.cs。
using System;
using System.Collections.Generic;
using System.Linq;

namespace ActionSystem.Editor.Workbench
{
    [Serializable]
    public sealed class WorkspaceDefinition
    {
        // 保持原 JSON 字段，工作区 ID 不随显示名或目录修改。
        public string Id;
        public string Category;
        public string DisplayName;
        public string FolderName;
        public int Order;
        public string Description;

        public WorkspaceDefinition Clone() => (WorkspaceDefinition)MemberwiseClone();
        public bool Validate(out string error)
        {
            error = null;
            if (string.IsNullOrWhiteSpace(Id) || string.IsNullOrWhiteSpace(DisplayName) || string.IsNullOrWhiteSpace(Category))
                error = "工作区 ID、名称、分类不能为空。";
            else if (!string.IsNullOrEmpty(FolderName) && (FolderName.Contains("..") || FolderName.Contains(":") ||
                FolderName.StartsWith("/") || FolderName.StartsWith("\\")))
                error = "目录分组必须为相对目录，不能包含父目录跳转。";
            return error == null;
        }
    }

    [Serializable]
    public sealed class WorkspaceCatalog
    {
        internal string SourcePath;
        internal string SourceText;
        public int SchemaVersion = 1;
        public List<string> Categories = new();
        public List<WorkspaceDefinition> Workspaces = new();
        public void Normalize()
        {
            Categories ??= new List<string>();
            Workspaces ??= new List<WorkspaceDefinition>();
            foreach (var workspace in Workspaces.Where(w => w != null))
                if (!string.IsNullOrWhiteSpace(workspace.Category) &&
                    !Categories.Contains(workspace.Category, StringComparer.OrdinalIgnoreCase))
                    Categories.Add(workspace.Category);
        }
    }
}
