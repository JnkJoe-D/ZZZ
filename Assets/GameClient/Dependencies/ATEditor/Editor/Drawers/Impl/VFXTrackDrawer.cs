using UnityEditor;
using UnityEngine;

namespace ATEditor.Editor
{
    [CustomDrawer(typeof(VFXTrack))]
    public class VFXTrackDrawer : TrackDrawer
    {
        internal static bool ShowBuffOutlines
        {
            get => EditorPrefs.GetBool("ATEditor.ShowBuffOutlines", true);
            set => EditorPrefs.SetBool("ATEditor.ShowBuffOutlines", value);
        }

        public override void DrawInspector(TrackBase track)
        {
            var vfxTrack = track as VFXTrack;
            if (vfxTrack == null) return;

            EditorGUILayout.LabelField("特效轨道", EditorStyles.boldLabel);
            base.DrawInspector(track);
            bool shown = EditorGUILayout.Toggle("显示 Buff 关联描边", ShowBuffOutlines);
            if (shown != ShowBuffOutlines) ShowBuffOutlines = shown;
            EditorGUILayout.HelpBox("关联条显示在首条可见特效轨道上，点击定位描边资产。时长由状态轨道的 Buff 片段决定。", MessageType.Info);
        }
    }
}
