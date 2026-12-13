using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ActionSystem.Editor;
using ActionSystem.Editor.Workbench;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Samples.Editor
{
    /// <summary>仅供新工作台测试：独立公共身份和制作配置，不同步 ATEditor 或旧业务工作区。</summary>
    [InitializeOnLoad]
    internal static class WorkbenchSampleSetup
    {
        private const string Root = "Assets/GameClient/Dependencies/ActionSystem/Sample/Workbench";

        [Serializable]
        private sealed class ProfileData
        {
            public string WorkspaceId;
            public string ActionDirectory;
            public string NamingTemplate;
            public List<string> SourceAssets;
        }

        [Serializable]
        private sealed class ProfilesData
        {
            public List<ProfileData> Profiles;
        }

        static WorkbenchSampleSetup()
        {
            if (WorkspaceStore.FilePath == "ProjectSettings/Workbench/Workspaces.json")
                WorkspaceStore.FilePath = Root + "/Workspaces.json";
            EditorApplication.delayCall += ConfigureProfiles;
            EditorApplication.projectChanged += ConfigureProfiles;
        }

        private static void ConfigureProfiles()
        {
            // 等导入完成再读取 SO；只补不存在的测试配置，不覆盖用户已经编辑的值或自动保存。
            var profiles = JsonUtility.FromJson<ProfilesData>(File.ReadAllText(Root + "/ActionProfiles.json",
                new System.Text.UTF8Encoding(false, true)));
            var settings = ActionWorkbenchSettings.instance;
            foreach (var profile in profiles.Profiles)
            {
                if (settings.Workspaces.Any(item => item.WorkspaceId == profile.WorkspaceId)) continue;
                var sources = profile.SourceAssets.Select(AssetDatabase.LoadAssetAtPath<ActionContentSourceAsset>).ToList();
                if (sources.Any(source => source == null)) continue;
                settings.Workspaces.Add(new ActionWorkspaceSettings
                {
                    WorkspaceId = profile.WorkspaceId,
                    ActionDirectory = profile.ActionDirectory,
                    NamingTemplate = profile.NamingTemplate,
                    Sources = sources
                });
            }
        }
    }
}
