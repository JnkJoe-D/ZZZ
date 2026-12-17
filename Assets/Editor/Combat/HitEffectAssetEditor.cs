using cfg.ZZZ;
using Game.GamePlay;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Combat
{
    [CustomEditor(typeof(HitEffectAsset))]
    public sealed class HitEffectAssetEditor : UnityEditor.Editor
    {
        private const string EntryClipboard = "ZZZ.HitEffect.Entry.v1";

        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            var id = serializedObject.FindProperty("_id");
            var workspaceId = serializedObject.FindProperty("_workspaceId");
            int nextId = EditorGUILayout.DelayedIntField("命中 ID", id.intValue);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_displayName"), new GUIContent("名称"));
            var nextWorkspace = HitEffectEditorSource.DrawWorkspaceSelector("所属公共工作区", workspaceId.stringValue);
            if (nextWorkspace != workspaceId.stringValue || nextId != id.intValue)
            {
                try
                {
                    var range = HitEffectEditorSource.RangeFor(nextWorkspace);
                    if (!range.Contains(nextId))
                        throw new System.InvalidOperationException($"该工作区的命中号段为 {range.first}–{range.last}。跨工作区请复制。");
                    foreach (var other in HitEffectEditorSource.Definitions)
                        if (other != target && other.Id == nextId)
                            throw new System.InvalidOperationException($"命中 ID {nextId} 已被 {other.Name} 占用。");
                    id.intValue = nextId;
                    workspaceId.stringValue = nextWorkspace;
                }
                catch (System.Exception error) { EditorUtility.DisplayDialog("命中配置无效", error.Message, "返回"); }
            }
            if (!string.IsNullOrEmpty(HitEffectEditorSource.WorkspaceError))
                EditorGUILayout.HelpBox(HitEffectEditorSource.WorkspaceError, MessageType.Error);
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_description"), new GUIContent("说明"));
            var asset = (HitEffectAsset)target;
            EditorGUILayout.HelpBox("已有引用使用命中ID。修改ID不会自动改写时间轴或招架配置；新增／复制会自动分配新ID。", MessageType.None);
            if (asset.Id <= 0) EditorGUILayout.HelpBox("ID必须大于0。已有时间轴和招架配置通过ID引用，改ID后需同步调用方。", MessageType.Error);
            int sameId = 0;
            foreach (var other in HitEffectEditorSource.Definitions) if (other.Id == asset.Id) sameId++;
            if (sameId > 1) EditorGUILayout.HelpBox("目录中存在重复ID，运行时初始化会拒绝加载。", MessageType.Error);
            EditorGUILayout.HelpBox("效果按列表顺序结算。沿用当前规则：第一条为受击方配置反馈或打断力的效果决定受击反馈。顿帧、特效及音效仍在时间轴检测配置中。", MessageType.Info);
            var effects = serializedObject.FindProperty("_effects");
            int remove = -1, from = -1, to = -1, copy = -1, savePreset = -1;
            string clipboard = SessionState.GetString(EntryClipboard, "");
            for (int i = 0; i < effects.arraySize; i++)
            {
                var item = effects.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label($"效果 {i + 1}", EditorStyles.boldLabel);
                        GUILayout.FlexibleSpace();
                        if (GUILayout.Button("复制", GUILayout.Width(42))) copy = i;
                        using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(clipboard)))
                            if (GUILayout.Button(new GUIContent("粘贴", "覆盖当前效果，可撤销"), GUILayout.Width(42)))
                                HitEffectPreset.Write(item, JsonUtility.FromJson<HitEffectEntry>(clipboard));
                        if (GUILayout.Button("存为预设", GUILayout.Width(68))) savePreset = i;
                        using (new EditorGUI.DisabledScope(i == 0)) if (GUILayout.Button("↑", GUILayout.Width(26))) { from = i; to = i - 1; }
                        using (new EditorGUI.DisabledScope(i == effects.arraySize - 1)) if (GUILayout.Button("↓", GUILayout.Width(26))) { from = i; to = i + 1; }
                        if (GUILayout.Button("删除", GUILayout.Width(42))) remove = i;
                    }
                    DrawEntry(item);
                }
            }
            if (remove >= 0) effects.DeleteArrayElementAtIndex(remove);
            else if (from >= 0) effects.MoveArrayElement(from, to);
            using (new EditorGUILayout.HorizontalScope())
            {
                if (GUILayout.Button("添加效果")) HitEffectPreset.Append(effects, new HitEffectEntry());
                if (GUILayout.Button("从预设添加 ▾")) HitEffectPreset.ShowMenu(asset);
                using (new EditorGUI.DisabledScope(string.IsNullOrEmpty(clipboard)))
                    if (GUILayout.Button("粘贴为新效果"))
                        HitEffectPreset.Append(effects, JsonUtility.FromJson<HitEffectEntry>(clipboard));
            }
            if (serializedObject.ApplyModifiedProperties()) HitEffectEditorSource.Invalidate();
            if (copy >= 0)
            {
                SessionState.SetString(EntryClipboard, JsonUtility.ToJson(asset.Effects[copy]));
                Repaint();
            }
            if (savePreset >= 0) HitEffectPreset.Save(asset.Effects[savePreset]);
        }

        internal static void DrawEntry(SerializedProperty item)
        {
            Field(item, nameof(HitEffectEntry.EffectType), "效果类型");
            Field(item, nameof(HitEffectEntry.EffectTarget), "作用目标");
            Field(item, nameof(HitEffectEntry.TriggerPolicy), "多段触发策略");
            Field(item, nameof(HitEffectEntry.Chance), "触发概率");

            var kind = (HitEffectType)item.FindPropertyRelative(nameof(HitEffectEntry.EffectType)).intValue;
            Field(item, nameof(HitEffectEntry.AttrId), "目标属性");
            Field(item, nameof(HitEffectEntry.Value), kind == HitEffectType.Damage ? "伤害倍率" : "属性增量");
            if (kind == HitEffectType.Damage)
            {
                Field(item, nameof(HitEffectEntry.DamageElement), "伤害属性");
                Field(item, nameof(HitEffectEntry.CanCrit), "允许暴击");
                Field(item, nameof(HitEffectEntry.DamageBonus), "额外增伤（0.2 为 20%）");
                Field(item, nameof(HitEffectEntry.AnomalyBuildup), "单次异常积蓄（满槽 100）");
            }
            if (kind == HitEffectType.ApplyBuff)
            {
                var buff = item.FindPropertyRelative(nameof(HitEffectEntry.BuffId));
                buff.intValue = BuffConfigEditor.Select("施加 Buff", buff.intValue);
                if (buff.intValue == 0) EditorGUILayout.HelpBox("请选择要施加的 Buff。", MessageType.Warning);
            }

            Field(item, nameof(HitEffectEntry.HitReaction), "受击反馈");
            if (kind == HitEffectType.Damage &&
                item.FindPropertyRelative(nameof(HitEffectEntry.EffectTarget)).intValue == (int)EffectTarget.Victim)
                EditorGUILayout.HelpBox("Heavy 为重击，实际造成伤害时可触发失衡连携。共享此效果的所有命中都会继承该设置。", MessageType.Info);
            Field(item, nameof(HitEffectEntry.InterruptLevel), "打断力");
        }

        private static void Field(SerializedProperty parent, string name, string label) =>
            EditorGUILayout.PropertyField(parent.FindPropertyRelative(name), new GUIContent(label), true);
    }
}
