using System.Collections.Generic;

namespace ActionSystem.Editor
{
    /// <summary>编辑器读取的工作区快照；不保存第二份角色配置或运行时默认动作。</summary>
    public sealed class ActionWorkspace
    {
        public string Id { get; }
        public string Category { get; }
        public string DisplayName { get; }
        public ActionWorkspace(string id, string category, string displayName)
        {
            Id = id;
            Category = category;
            DisplayName = displayName;
        }
    }

    /// <summary>项目可替换工作区与动作范围；预览参数由 ATEditor 扩展管理。</summary>
    public interface IActionWorkspaceSource
    {
        IReadOnlyList<ActionWorkspace> GetWorkspaces();
        ActionWorkspace InferWorkspace(ActionConfigAsset action);
        /// <param name="workspaceId">null 表示全部通用动作，包括尚未归属工作区的动作。</param>
        IReadOnlyList<ActionConfigAsset> GetActions(string workspaceId);
        void OpenWorkspaceManager();
    }
}
