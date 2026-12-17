using UnityEngine;
using UnityEditor;

namespace ATEditor.Editor
{
    [CustomDrawer(typeof(OutlineClip))]
    public sealed class OutlineClipDrawer : ClipDrawer
    {
        private static bool _base = true;
        public override void DrawInspector(ClipBase data)
        {
            var c = (OutlineClip)data;
            EditorGUI.BeginChangeCheck();
            DrawBaseClipCard(c, ref _base);
            c.profile = (CharacterOutlineProfile)EditorGUILayout.ObjectField("描边效果", c.profile,
                typeof(CharacterOutlineProfile), false);
            c.independent = EditorGUILayout.Popup("生命周期", c.independent ? 1 : 0,
                new[] { "跟随片段", "独立计时" }) == 1;
            if (c.independent)
            {
                c.seconds = Mathf.Max(.01f, EditorGUILayout.FloatField("持续时间（秒）", c.seconds));
                EditorGUILayout.HelpBox("进入片段后由角色独立计时，切招不移除。预览仅在片段范围内显示。", MessageType.Info);
            }
            if (!c.profile) EditorGUILayout.HelpBox("请选择角色描边配置。", MessageType.Warning);
            else
            {
                if (GUILayout.Button("编辑 " + c.profile.name)) Selection.activeObject = c.profile;
                c.overrideColor = EditorGUILayout.Toggle("覆盖颜色", c.overrideColor);
                if (c.overrideColor) c.color = EditorGUILayout.ColorField("描边颜色", c.color);
                c.overrideWidth = EditorGUILayout.Toggle("覆盖宽度", c.overrideWidth);
                if (c.overrideWidth) c.width = EditorGUILayout.Slider("宽度（像素）", c.width, 1, 8);
                c.overrideIntensity = EditorGUILayout.Toggle("覆盖亮度", c.overrideIntensity);
                if (c.overrideIntensity) c.intensity = Mathf.Max(0, EditorGUILayout.FloatField("亮度", c.intensity));
                c.overridePriority = EditorGUILayout.Toggle("覆盖优先级", c.overridePriority);
                if (c.overridePriority) c.priority = EditorGUILayout.IntField("优先级", c.priority);
            }
            if (EditorGUI.EndChangeCheck()) MarkTimelineDirty("修改角色描边片段");
        }

        public override void DrawTimelineGUI(ClipBase data, Rect rect, ATEditorState state, Color color, string name)
        {
            var c = (OutlineClip)data;
            base.DrawTimelineGUI(data, rect, state, c.overrideColor ? c.color : c.profile ? c.profile.color : color, name);
        }
    }
}
