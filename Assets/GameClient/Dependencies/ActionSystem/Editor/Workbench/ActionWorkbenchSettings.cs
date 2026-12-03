using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using ActionSystem.Editor.Workbench;

namespace ActionSystem.Editor
{
    public enum ActionConflictPolicy
    {
        Skip = 0,       // 跳过已存在资产 (Skip)
        Overwrite = 1   // 覆盖同步资产内容 (Overwrite)
    }

    [Serializable]
    public sealed class ActionGlobalWorkbenchConfig
    {
        public string ActionConfigRoot = "Assets/Actions";
        public string NamingTemplate = ActionWorkbenchSettings.DefaultNamingTemplate;
        public ActionConflictPolicy DefaultConflictPolicy = ActionConflictPolicy.Skip;

        // 全局共享数据源列表与默认数据源配置
        public List<ActionContentSourceAsset> GlobalSources = new();
        public ActionContentSourceAsset DefaultSource;

        public ActionGlobalWorkbenchConfig Clone() => new()
        {
            ActionConfigRoot = ActionConfigRoot,
            NamingTemplate = NamingTemplate,
            DefaultConflictPolicy = DefaultConflictPolicy,
            GlobalSources = new List<ActionContentSourceAsset>(GlobalSources ?? new List<ActionContentSourceAsset>()),
            DefaultSource = DefaultSource
        };
    }

    public sealed class EffectiveActionConfig
    {
        public string ActionDirectory;
        public bool IsActionDirOverridden;
        public string NamingTemplate;
        public bool IsNamingTemplateOverridden;
        public ActionConflictPolicy ConflictPolicy;
        public List<ActionContentSourceAsset> Sources = new();
        public bool IsSourceOverridden;
        public ActionContentSourceAsset PrimarySource => Sources.Count > 0 ? Sources[0] : null;
    }

    [Serializable]
    public sealed class ActionWorkspaceSettings
    {
        public string WorkspaceId;
        public string ActionDirectory;
        public string NamingTemplate;
        public List<ActionContentSourceAsset> Sources = new();

        public ActionContentSourceAsset CustomSource
        {
            get => (Sources != null && Sources.Count > 0) ? Sources[0] : null;
            set
            {
                Sources ??= new List<ActionContentSourceAsset>();
                Sources.Clear();
                if (value != null) Sources.Add(value);
            }
        }
    }

    [FilePath("ProjectSettings/ActionSystemWorkbench.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class ActionWorkbenchSettings : ScriptableSingleton<ActionWorkbenchSettings>
    {
        public const string DefaultNamingTemplate = "{WorkspaceName}_Action_{FilterName}";

        public ActionGlobalWorkbenchConfig Global = new();
        public List<ActionWorkspaceSettings> Workspaces = new();

        public ActionWorkspaceSettings Get(WorkspaceDefinition workspace, bool create = false)
        {
            if (workspace == null) return null;
            var settings = Workspaces.Find(item => item.WorkspaceId == workspace.Id);
            if (settings == null && create)
            {
                settings = new ActionWorkspaceSettings
                {
                    WorkspaceId = workspace.Id,
                    ActionDirectory = string.Empty,
                    NamingTemplate = string.Empty
                };
                Workspaces.Add(settings);
            }
            return settings;
        }

        public EffectiveActionConfig ResolveEffective(WorkspaceDefinition workspace)
        {
            if (workspace == null) return new EffectiveActionConfig();
            var wsSettings = Get(workspace);
            string folder = string.IsNullOrWhiteSpace(workspace.FolderName) ? workspace.Id : workspace.FolderName;

            bool hasDirOverride = wsSettings != null && !string.IsNullOrWhiteSpace(wsSettings.ActionDirectory);
            string globalRoot = !string.IsNullOrWhiteSpace(Global.ActionConfigRoot) ? Global.ActionConfigRoot.Replace('\\', '/').TrimEnd('/') : "Assets/Actions";
            string actionDir = hasDirOverride ? wsSettings.ActionDirectory : $"{globalRoot}/{folder}";

            bool hasTplOverride = wsSettings != null && !string.IsNullOrWhiteSpace(wsSettings.NamingTemplate);
            string tpl = hasTplOverride ? wsSettings.NamingTemplate :
                (!string.IsNullOrWhiteSpace(Global.NamingTemplate) ? Global.NamingTemplate : ActionWorkbenchSettings.DefaultNamingTemplate);

            // 数据源解析：角色专属覆盖优先；未覆盖则自动继承全局默认数据源
            ActionContentSourceAsset activeSource = null;
            bool hasSourceOverride = false;

            if (wsSettings != null && wsSettings.CustomSource != null)
            {
                activeSource = wsSettings.CustomSource;
                hasSourceOverride = true;
            }
            else if (Global.DefaultSource != null)
            {
                activeSource = Global.DefaultSource;
            }
            else if (Global.GlobalSources != null && Global.GlobalSources.Count > 0)
            {
                activeSource = Global.GlobalSources.Find(s => s != null);
            }

            var resolvedSources = activeSource != null
                ? new List<ActionContentSourceAsset> { activeSource }
                : new List<ActionContentSourceAsset>();

            return new EffectiveActionConfig
            {
                ActionDirectory = actionDir,
                IsActionDirOverridden = hasDirOverride,
                NamingTemplate = tpl,
                IsNamingTemplateOverridden = hasTplOverride,
                ConflictPolicy = Global.DefaultConflictPolicy,
                Sources = resolvedSources,
                IsSourceOverridden = hasSourceOverride
            };
        }

        public void SaveSettings() => Save(true);
        public static string WorkspaceName(WorkspaceDefinition workspace) =>
            string.IsNullOrWhiteSpace(workspace.FolderName) ? workspace.Id :
                Path.GetFileName(workspace.FolderName.Replace('\\', '/').TrimEnd('/'));
    }
}
