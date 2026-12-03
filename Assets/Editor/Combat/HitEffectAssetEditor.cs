using cfg.ZZZ;
using Game.GamePlay;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Combat
{
    [CustomEditor(typeof(HitEffectAsset))]
    public sealed class HitEffectAssetEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_id"), new GUIContent("命中 ID"));
            EditorGUILayout.PropertyField(serializedObject.FindProperty("_displayName"), new GUIContent("名称"));
            var workspaceId = serializedObject.FindProperty("_workspaceId");
            workspaceId.stringValue = HitEffectEditorSource.DrawWorkspaceSelector("所属公共工作区", workspaceId.stringValue);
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
            int remove = -1, from = -1, to = -1;
            for (int i = 0; i < effects.arraySize; i++)
            {
                var item = effects.GetArrayElementAtIndex(i);
                using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                {
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField($"效果 {i + 1}", EditorStyles.boldLabel);
                        using (new EditorGUI.DisabledScope(i == 0)) if (GUILayout.Button("↑", GUILayout.Width(26))) { from = i; to = i - 1; }
                        using (new EditorGUI.DisabledScope(i == effects.arraySize - 1)) if (GUILayout.Button("↓", GUILayout.Width(26))) { from = i; to = i + 1; }
                        if (GUILayout.Button("删除", GUILayout.Width(42))) remove = i;
                    }
                    Field(item, nameof(HitEffectEntry.EffectType), "效果类型");
                    Field(item, nameof(HitEffectEntry.EffectTarget), "作用目标");
                    Field(item, nameof(HitEffectEntry.TriggerPolicy), "多段触发策略");
                    Field(item, nameof(HitEffectEntry.Chance), "触发概率");

                    var kind = (HitEffectType)item.FindPropertyRelative(nameof(HitEffectEntry.EffectType)).intValue;
                    Field(item, nameof(HitEffectEntry.AttrId), "目标属性");
                    Field(item, nameof(HitEffectEntry.Value), kind == HitEffectType.Damage ? "伤害倍率" : "属性增量");
                    Field(item, nameof(HitEffectEntry.BuffId), "Buff ID");

                    Field(item, nameof(HitEffectEntry.HitReaction), "受击反馈");
                    Field(item, nameof(HitEffectEntry.InterruptLevel), "打断力");
                }
            }
            if (remove >= 0) effects.DeleteArrayElementAtIndex(remove);
            else if (from >= 0) effects.MoveArrayElement(from, to);
            if (GUILayout.Button("添加效果"))
            {
                int index = effects.arraySize++;
                var item = effects.GetArrayElementAtIndex(index);
                item.FindPropertyRelative("EffectType").intValue = (int)HitEffectType.Damage;
                item.FindPropertyRelative("EffectTarget").intValue = (int)EffectTarget.Victim;
                item.FindPropertyRelative("TriggerPolicy").intValue = (int)EffectTriggerPolicy.EveryHit;
                item.FindPropertyRelative("AttrId").intValue = 0;
                item.FindPropertyRelative("Value").floatValue = 1f;
                item.FindPropertyRelative("BuffId").intValue = 0;
                item.FindPropertyRelative("Chance").floatValue = 1f;
                item.FindPropertyRelative("HitReaction").intValue = 0;
                item.FindPropertyRelative("InterruptLevel").intValue = 0;
            }
            if (serializedObject.ApplyModifiedProperties()) HitEffectEditorSource.Invalidate();
        }
        private static void Field(SerializedProperty parent, string name, string label) =>
            EditorGUILayout.PropertyField(parent.FindPropertyRelative(name), new GUIContent(label), true);
    }
}
