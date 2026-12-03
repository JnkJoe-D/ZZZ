// 对应旧 ActionTransitionWorkspaceService；只替换数据边界，不复制角色数据库或读取旧业务路径。
using System;
using System.Collections.Generic;
using System.Linq;
using ATEditor;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor.ActionTransition
{
    public static class ActionTransitionWorkspaceService
    {
        /// <summary>独立预览能力入口；默认由工作台手选模型，不读取旧角色的默认模型。</summary>
        public static Func<ActionWorkspace, GameObject> PreviewPrefabProvider { get; set; }
        /// <summary>额外导出入口，例如项目自己的 JSON 保存；默认保存实际时间轴 SO。</summary>
        public static Action<ActionTimeline> AdditionalTimelineSave { get; set; }
        public static IReadOnlyList<ActionWorkspace> GetAllWorkspaces() => ActionEditorSources.WorkspaceSource.GetWorkspaces();
        public static ActionWorkspace InferWorkspace(ActionConfigAsset action) => ActionEditorSources.WorkspaceSource.InferWorkspace(action);
        public static List<ActionConfigAsset> GetActionsForWorkspace(ActionWorkspace workspace) =>
            ActionEditorSources.WorkspaceSource.GetActions(workspace.Id).ToList();
        public static GameObject GetPreviewPrefab(ActionWorkspace workspace) => PreviewPrefabProvider?.Invoke(workspace);
        public static void OpenWorkspaceManager() => ActionEditorSources.WorkspaceSource.OpenWorkspaceManager();
        public static void SaveTimeline(ActionTimeline timeline)
        {
            EditorUtility.SetDirty(timeline);
            AssetDatabase.SaveAssetIfDirty(timeline);
            AdditionalTimelineSave?.Invoke(timeline);
        }
    }
}
