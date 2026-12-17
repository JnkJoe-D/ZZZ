using UnityEditor;

namespace ZZZ.Editor.Cinematics
{
    public static class EllenShotBuilder
    {
        private static readonly UltimateShotBuilder Ellen = new UltimateShotBuilder(
            "Ellen", "艾莲", "Avatar_Female_Size02_Ellen", "_Start");

        [MenuItem("Tools/ZZZ/镜头样例/艾莲/打开首版预览")]
        public static void Open() => Ellen.Open();

        [MenuItem("Tools/ZZZ/镜头样例/艾莲/按构图表生成新副本")]
        public static void Generate() => Ellen.Generate();
    }
}
