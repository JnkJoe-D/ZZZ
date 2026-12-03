namespace UnityEngine {
    public class Object { public string name = ""; }
    public class TextAsset : Object { }
}
namespace UnityEditor {
    public static class AssetDatabase {
        public static T LoadAssetAtPath<T>(string path) where T : UnityEngine.Object => null;
        public static string GetAssetPath(UnityEngine.Object obj) => "";
        public static void SaveAssets() { }
    }
    public static class EditorUtility { public static void SetDirty(UnityEngine.Object obj) { } }
}
namespace ATEditor { public class ActionTimeline : UnityEngine.Object { } }
namespace Game.GamePlay {
    public class ActionConfigAsset : UnityEngine.Object {
        public string Name = "";
        public UnityEngine.TextAsset TimelineAsset;
        public ATEditor.ActionTimeline actionTimelineSO;
    }
}
namespace Game.Editor.Workspace {
    public class SharedWorkspaceDefinition {
        public string Id = "Role_Ellen", Category = "Role", FolderName = "Ellen", DisplayName = "Ellen";
    }
    public static class WorkbenchPathResolver { public static bool IsPathTraversing(string path) => path.Contains(".."); }
}
namespace Game.Editor.Workbench {
    public class EffectiveWorkbenchConfig {
        public string RoleName = "Ellen", ActionConfigDirectory = "ProbeOnlyAssets", TimelineJsonDirectory = "ProbeJson", TimelineAssetDirectory = "ProbeSO";
    }
    public class LubanCharacterInfo { }
    public class SkillTableItem { public int SkillId; public string SkillName = ""; }
}
