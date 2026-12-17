using UnityEditor;

namespace ZZZ.Editor.Cinematics
{
    public static class QingYiShotBuilder
    {
        private static readonly UltimateShotBuilder QingYi = new UltimateShotBuilder(
            "QingYi", "青衣", "Avatar_Female_Size01_QingYi", "_Start1");

        [MenuItem("Tools/ZZZ/镜头样例/青衣/打开首版预览")]
        public static void Open() => QingYi.Open();

        [MenuItem("Tools/ZZZ/镜头样例/青衣/按构图表生成新副本")]
        public static void Generate() => QingYi.Generate();
    }
}
