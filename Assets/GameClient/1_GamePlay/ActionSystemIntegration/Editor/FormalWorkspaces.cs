using System.IO;
using System.Linq;
using ActionSystem.Editor;
using ActionSystem.Editor.Workbench;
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
        static FormalWorkspaces() => EditorApplication.delayCall += UseProjectCatalog;

        private static void UseProjectCatalog()
        {
            if (File.Exists(CatalogPath)) WorkspaceStore.FilePath = CatalogPath;
        }

        [MenuItem("Tools/ActionSystem/正式接入/F03 配置正式制作工作区")]
        public static void Configure()
        {
            var catalog = WorkspaceStore.Load();
            WorkspaceStore.FilePath = CatalogPath;
            if (File.Exists(CatalogPath)) catalog = WorkspaceStore.Load();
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
            WorkspaceStore.Save(catalog);
            ActionWorkbenchSettings.instance.SaveSettings();
            Debug.Log("[F03] 三个正式工作区已配置，复用 JSON 数据源、动作／过渡工作台；未运行测试。");
        }
    }
}
