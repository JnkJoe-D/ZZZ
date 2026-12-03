using System.IO;
using UnityEditor;

namespace Game.GamePlay.ActionSystemIntegration.Editor
{
    /// <summary>正式内容与制作入口共用的路径，不依赖历史复制工具。</summary>
    public static class FormalActionPaths
    {
        public const string Root = "Assets/Content/Unity/Serializations/ScriptableObjects/ActionSystem";
        public const string ScenePath = "Assets/Scenes/ActionDemo.unity";
        public const string TeamPath = Root + "/TeamConfig.asset";
        public const string MonsterConfigPath = Root + "/TyrfingInfested/SourceConfigs/TyrfingInfested_Config.asset";
        public const string SystemPath = "Assets/GameClient/1_GamePlay/ActionSystemIntegration/Configuration/ActionSystemConfig.asset";

        internal static void EnsureFolder(string path)
        {
            if (AssetDatabase.IsValidFolder(path)) return;
            string parent = Path.GetDirectoryName(path).Replace('\\', '/');
            EnsureFolder(parent);
            if (string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, Path.GetFileName(path)))) throw new IOException(path);
        }
    }
}
