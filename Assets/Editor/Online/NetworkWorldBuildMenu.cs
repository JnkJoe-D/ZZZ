using UnityEditor;

namespace Game.Editor.Online
{
    internal static class NetworkWorldBuildMenu
    {
        [MenuItem("Tools/Online/Build NetworkWorld (Windows)")]
        private static void Build() =>
            ClientPlayerBuild.BuildWindows(ClientPlayerBuild.NetworkWorldScene, "NetworkWorld");

        [MenuItem("Tools/Online/Build NetworkActionDemoE02 (Windows)")]
        private static void BuildCharacterPilot() =>
            ClientPlayerBuild.BuildWindows(ClientPlayerBuild.NetworkCharacterPilotScene, "NetworkActionDemoE02");

        [MenuItem("Tools/Online/Build NetworkActionWorld (Windows)")]
        private static void BuildPartyWorld() =>
            ClientPlayerBuild.BuildWindows(ClientPlayerBuild.NetworkActionWorldScene, "NetworkActionWorld");

        [MenuItem("Tools/Online/Build NetworkActionDemo (Windows)")]
        private static void BuildActionDemo() =>
            ClientPlayerBuild.BuildWindows(ClientPlayerBuild.NetworkActionDemoScene, "NetworkActionDemo");
    }
}
