using System;
using System.Linq;
using ATEditor;
using ATEditor.Editor;
using Game.GamePlay;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Combat
{
    [InitializeOnLoad, CustomEditor(typeof(BuffConfigAsset))]
    public sealed class BuffConfigEditor : UnityEditor.Editor
    {
        private static BuffConfigAsset[] _items;
        private static BuffConfigAsset[] Items => _items ??= Resources.LoadAll<BuffConfigAsset>(BuffConfigAsset.Folder)
            .OrderBy(b => b.configId).ToArray();

        static BuffConfigEditor()
        {
            ActionInspectorBase.BuffSelector = Select;
            ActionInspectorBase.BuffPreview = Preview;
            ActionInspectorBase.BuffOutline = id => BuffConfigAsset.Find(id)?.visuals?.OfType<CharacterOutlineProfile>().OrderByDescending(v => v.priority).FirstOrDefault();
            EditorApplication.projectChanged += Refresh;
            Undo.undoRedoPerformed += Refresh;
        }

        private static void Refresh()
        {
            _items = null;
            BuffConfigAsset.Invalidate();
        }

        internal static int Select(string label, int id)
        {
            using var row = new EditorGUILayout.HorizontalScope();
            var ids = new[] { 0 }.Concat(Items.Select(item => item.configId)).ToArray();
            var names = new[] { "无" }.Concat(Items.Select(item => $"[{item.configId}] {item.displayName}")).ToArray();
            if (!ids.Contains(id))
            {
                ids = ids.Append(id).ToArray();
                names = names.Append($"缺少配置 [{id}]").ToArray();
            }
            int selected = EditorGUILayout.IntPopup(label, id, names, ids);
            var config = BuffConfigAsset.Find(selected);
            using (new EditorGUI.DisabledScope(!config))
            {
                if (GUILayout.Button("定位", GUILayout.Width(42))) EditorGUIUtility.PingObject(config);
                if (GUILayout.Button("编辑", GUILayout.Width(42))) Selection.activeObject = config;
            }
            return selected;
        }

        private static void Preview(int id)
        {
            var config = BuffConfigAsset.Find(id);
            if (!config) { EditorGUILayout.HelpBox("请选择有效的完整 Buff 配置。", MessageType.Warning); return; }
            EditorGUILayout.LabelField("底层逻辑", config.logicBuffId.ToString());
            foreach (var visual in config.visuals)
            {
                if (!visual) continue;
                using var row = new EditorGUILayout.HorizontalScope();
                if (visual is CharacterOutlineProfile profile)
                    EditorGUI.DrawRect(GUILayoutUtility.GetRect(18, 18, GUILayout.Width(18)), profile.color);
                if (GUILayout.Button(visual.name, EditorStyles.linkLabel)) Selection.activeObject = visual;
            }
        }

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("configId"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("displayName"));
            var logic = serializedObject.FindProperty("logicBuffId");
            var source = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/Configs/zzz_tbbuff.json");
            if (source)
            {
                var rows = SimpleJSON.JSON.Parse(source.text).Children.ToArray();
                var ids = rows.Select(b => b["id"].AsInt).ToArray();
                var names = rows.Select(b => $"[{b["id"].AsInt}] {b["name"].Value}").ToArray();
                logic.intValue = EditorGUILayout.IntPopup("底层逻辑 Buff", logic.intValue, names, ids);
                if (!ids.Contains(logic.intValue)) EditorGUILayout.HelpBox("请选择有效的底层逻辑。", MessageType.Error);
            }
            else EditorGUILayout.PropertyField(logic);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("exclusiveGroup"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("visuals"), true);
            var vision = serializedObject.FindProperty("scaleMonsters");
            EditorGUILayout.PropertyField(vision);
            if (vision.boolValue)
            {
                EditorGUILayout.PropertyField(serializedObject.FindProperty("monsterScale"));
                EditorGUILayout.PropertyField(serializedObject.FindProperty("smoothRecover"));
                EditorGUILayout.HelpBox("仅用于独立计时的回避支援增益，持续时间来自底层 Buff。", MessageType.Info);
            }
            if (serializedObject.ApplyModifiedProperties()) Refresh();
            var item = (BuffConfigAsset)target;
            if (!AssetDatabase.GetAssetPath(item).Contains("/Resources/CombatBuffs/"))
                EditorGUILayout.HelpBox("请放入 Resources/CombatBuffs 目录或其子目录。", MessageType.Error);
            if (Items.Any(other => other != item && other.configId == item.configId))
                EditorGUILayout.HelpBox("完整配置 ID 重复，发布前请修改。", MessageType.Error);
            EditorGUILayout.HelpBox("持续时间、层数和刷新规则继承底层逻辑。片段托管时由片段决定结束时刻。", MessageType.Info);
        }
    }

    [ProcessBinding(typeof(BuffClip), ATEditor.PlayMode.EditorPreview)]
    public sealed class BuffPreviewProcess : ProcessBase<BuffClip>
    {
        private BuffConfigAsset.VisualGroup _visuals;
        public override void OnEnter()
        {
            Release();
            _visuals = BuffConfigAsset.Find(clip.buffId)?.PlayVisuals(context.Owner);
            OnSeek(context.CurrentTime);
        }
        public override void OnUpdate(float currentTime, float deltaTime) => OnSeek(currentTime);
        public override void OnSeek(float targetTime) => _visuals?.Sample(targetTime - clip.StartTime, clip.Duration);
        private void Release() { _visuals?.Dispose(); _visuals = null; }
        public override void OnExit() => Release();
        public override void OnStop() => Release();
        public override void OnDisable() => Release();
        public override void Reset() { Release(); base.Reset(); }
    }
}
