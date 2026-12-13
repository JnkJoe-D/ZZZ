using System;
using System.IO;
using System.Linq;
using ActionSystem.Editor;
using ActionSystem.Editor.Workbench;
using ActionSystem.Editor.ActionTransition;
using ATEditor.Editor;
using Game.Editor.Workspace;
using UnityEditor;
using UnityEngine;

namespace Game.GamePlay.ActionSystemIntegration.Editor
{
    /// <summary>项目级制作配置，复用通用工作台；不改 Sample 的身份文件或 ATEditor 预览配置。</summary>
    [InitializeOnLoad]
    public static class FormalWorkspaces
    {
        public const string CatalogPath = "ProjectSettings/Workbench/ActionDemoWorkspaces.json";
        public const string SourcePath = "Assets/GameClient/1_GamePlay/ActionSystemIntegration/Editor/Configuration/SkillActionSource.asset";
        static FormalWorkspaces()
        {
            WorkspaceStore.FilePath = CatalogPath;
            ATEditorWorkspaceDatabase.UseCatalog(new ProjectWorkspaceCatalog());
            WorkspaceSettingsPage.DrawTimelineWorkspace = DrawTimelineWorkspace;
            ActionTransitionWorkspaceService.PreviewPrefabProvider =
                workspace => workspace == null ? null : ATEditorWorkspaceDatabase.Instance.GetWorkspaceById(workspace.Id)?.PreviewPrefab;
        }

        private static void DrawTimelineWorkspace(string id)
        {
            var database = ATEditorWorkspaceDatabase.Instance;
            var workspace = database.GetWorkspaceById(id);
            if (workspace == null) return;
            EditorGUILayout.LabelField("时间轴目录", database.GetWorkspaceAssetDirectory(workspace));
            EditorGUILayout.LabelField("时间轴预览", workspace.PreviewPrefab == null ? "未绑定" : workspace.PreviewPrefab.name);
            if (GUILayout.Button("打开时间轴工作区")) ATWorkspaceManagerWindow.OpenForWorkspace(id);
        }

        private sealed class ProjectWorkspaceCatalog : IATWorkspaceCatalog
        {
            public event Action Changed
            {
                add => WorkspaceStore.Changed += value;
                remove => WorkspaceStore.Changed -= value;
            }

            public SharedWorkspaceData Read()
            {
                var catalog = WorkspaceStore.Load(CatalogPath);
                return new SharedWorkspaceData
                {
                    Categories = catalog.Categories,
                    Workspaces = catalog.Workspaces.OrderBy(item => item.Order).Select(item =>
                        new SharedWorkspaceDefinition(item.Id, item.Category, item.DisplayName, item.FolderName,
                            item.Order, item.Description)).ToList()
                };
            }

            public void SaveIdentity(SharedWorkspaceDefinition workspace, string id, bool creating)
            {
                var catalog = WorkspaceStore.Load(CatalogPath);
                var target = catalog.Workspaces.FirstOrDefault(item =>
                    string.Equals(item.Id, id, StringComparison.OrdinalIgnoreCase));
                if (creating == (target != null))
                    throw new InvalidOperationException($"工作区 {id} 已变更，请刷新后再试。");
                if (workspace == null)
                    catalog.Workspaces.Remove(target);
                else
                {
                    if (target == null)
                    {
                        target = new WorkspaceDefinition { Id = id, Order = workspace.Order, Description = workspace.Description };
                        catalog.Workspaces.Add(target);
                    }
                    target.DisplayName = workspace.DisplayName;
                    target.Category = workspace.Category;
                    target.FolderName = workspace.FolderName;
                    if (!target.Validate(out string error)) throw new InvalidOperationException(error);
                }
                WorkspaceStore.Save(catalog, CatalogPath);
            }
        }

        [MenuItem("Tools/ActionSystem/正式接入/F03 配置正式制作工作区")]
        public static void Configure()
        {
            var catalog = WorkspaceStore.Load(CatalogPath);
            FormalActionPaths.EnsureFolder(Path.GetDirectoryName(SourcePath).Replace('\\', '/'));
            var source = AssetDatabase.LoadAssetAtPath<JsonActionContentSourceAsset>(SourcePath);
            if (source == null)
            {
                source = ScriptableObject.CreateInstance<JsonActionContentSourceAsset>();
                using var serialized = new SerializedObject(source);
                serialized.FindProperty("_jsonFile").objectReferenceValue = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Configs/zzz_tbskill.json");
                serialized.FindProperty("_displayName").stringValue = "正式技能动作表";
                serialized.ApplyModifiedPropertiesWithoutUndo();
                AssetDatabase.CreateAsset(source, SourcePath);
            }
            foreach (string actor in new[] { "Ellen", "QingYi", "TyrfingInfested" })
            {
                string category = actor == "TyrfingInfested" ? "Monster" : "Role";
                string id = category + "_" + actor;
                var workspace = catalog.Workspaces.FirstOrDefault(item => item.Id == id);
                if (workspace == null)
                {
                    workspace = new WorkspaceDefinition { Id = id, Category = category, DisplayName = actor, FolderName = category + "/" + actor };
                    catalog.Workspaces.Add(workspace);
                }
                var profile = ActionWorkbenchSettings.instance.Get(workspace, true);
                profile.ActionDirectory = FormalActionPaths.Root + "/" + actor + "/Actions";
                profile.NamingTemplate = ActionWorkbenchSettings.DefaultNamingTemplate;
                profile.CustomSource = source;
                if (source.GetItems(workspace).Count == 0) throw new InvalidDataException("动作表没有该工作区条目：" + actor);
            }
            WorkspaceStore.Save(catalog, CatalogPath);
            ActionWorkbenchSettings.instance.SaveSettings();
            Debug.Log("[F03] 三个正式工作区已配置，复用 JSON 数据源、动作／过渡工作台；未运行测试。");
        }
    }
}
