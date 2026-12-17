using System.IO;
using System.Linq;
using cfg.ZZZ;
using Game.GamePlay;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Combat
{
    /// <summary>仅供制作使用。添加时复制完整效果项，不登记命中 ID，也不绑定运行时引用。</summary>
    public sealed class HitEffectPreset : ScriptableObject
    {
        [SerializeField, InspectorName("效果")] private HitEffectEntry _effect = new();

        internal static void Save(HitEffectEntry entry)
        {
            string path = EditorUtility.SaveFilePanelInProject("保存单项效果预设", "新效果预设", "asset",
                "建议保存在 Assets/Editor/Combat 下，可在 Project 中重命名或删除。", "Assets/Editor/Combat");
            if (string.IsNullOrEmpty(path)) return;
            var preset = CreateInstance<HitEffectPreset>();
            preset._effect = JsonUtility.FromJson<HitEffectEntry>(JsonUtility.ToJson(entry));
            // 不覆盖同名资产，避免破坏已有预设或其他配置。
            AssetDatabase.CreateAsset(preset, AssetDatabase.GenerateUniqueAssetPath(path));
            Undo.RegisterCreatedObjectUndo(preset, "保存效果预设");
            EditorGUIUtility.PingObject(preset);
        }

        internal static void ShowMenu(HitEffectAsset target)
        {
            var menu = new GenericMenu();
            void Add(string name, HitEffectEntry entry) =>
                menu.AddItem(new GUIContent(name), false, () =>
                {
                    if (!target) return;
                    using var data = new SerializedObject(target);
                    Append(data.FindProperty("_effects"), entry);
                    if (data.ApplyModifiedProperties()) HitEffectEditorSource.Invalidate();
                });

            Add("伤害/轻击", new HitEffectEntry { HitReaction = HitReactionType.Light });
            Add("伤害/重击", new HitEffectEntry { HitReaction = HitReactionType.Heavy });
            Add("属性/攻击者能量", new HitEffectEntry { EffectType = HitEffectType.ModifyAttribute,
                EffectTarget = EffectTarget.Attacker, AttrId = GamePlay.AttributeId.Energy });
            Add("属性/攻击者喧响", new HitEffectEntry { EffectType = HitEffectType.ModifyAttribute,
                EffectTarget = EffectTarget.Attacker, AttrId = GamePlay.AttributeId.Decibel });
            Add("施加 Buff", new HitEffectEntry { EffectType = HitEffectType.ApplyBuff });
            menu.AddSeparator("");
            var paths = AssetDatabase.FindAssets("t:HitEffectPreset", new[] { "Assets" })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path).ToArray();
            if (paths.Length == 0) menu.AddDisabledItem(new GUIContent("使用「存为预设」添加自定义效果"));
            foreach (var path in paths)
            {
                var preset = AssetDatabase.LoadAssetAtPath<HitEffectPreset>(path);
                if (!preset || preset._effect == null) continue;
                string label = Path.GetFileNameWithoutExtension(path);
                if (paths.Count(p => Path.GetFileNameWithoutExtension(p) == label) > 1)
                    label = path.Substring(7, path.Length - 13);
                Add("自定义/" + label, preset._effect);
                menu.AddItem(new GUIContent("管理预设/" + label), false, () => Selection.activeObject = preset);
            }
            menu.ShowAsContext();
        }

        internal static void Append(SerializedProperty effects, HitEffectEntry entry)
        {
            int index = effects.arraySize++;
            Write(effects.GetArrayElementAtIndex(index), entry);
        }

        // 显式写入隐藏字段，避免 Unity 扩容时沿用上一项的值。
        internal static void Write(SerializedProperty item, HitEffectEntry entry)
        {
            SerializedProperty Field(string name) => item.FindPropertyRelative(name);
            Field(nameof(entry.EffectType)).intValue = (int)entry.EffectType;
            Field(nameof(entry.EffectTarget)).intValue = (int)entry.EffectTarget;
            Field(nameof(entry.TriggerPolicy)).intValue = (int)entry.TriggerPolicy;
            Field(nameof(entry.AttrId)).intValue = (int)entry.AttrId;
            Field(nameof(entry.Value)).floatValue = entry.Value;
            Field(nameof(entry.DamageElement)).intValue = (int)entry.DamageElement;
            Field(nameof(entry.CanCrit)).boolValue = entry.CanCrit;
            Field(nameof(entry.DamageBonus)).floatValue = entry.DamageBonus;
            Field(nameof(entry.AnomalyBuildup)).floatValue = entry.AnomalyBuildup;
            Field(nameof(entry.BuffId)).intValue = entry.BuffId;
            Field(nameof(entry.Chance)).floatValue = entry.Chance;
            Field(nameof(entry.HitReaction)).intValue = (int)entry.HitReaction;
            Field(nameof(entry.InterruptLevel)).intValue = entry.InterruptLevel;
        }
    }

    [CustomEditor(typeof(HitEffectPreset))]
    internal sealed class HitEffectPresetEditor : UnityEditor.Editor
    {
        public override void OnInspectorGUI()
        {
            serializedObject.Update();
            EditorGUILayout.HelpBox("修改仅影响以后添加的效果，已添加的效果保持原值。", MessageType.Info);
            HitEffectAssetEditor.DrawEntry(serializedObject.FindProperty("_effect"));
            serializedObject.ApplyModifiedProperties();
        }
    }
}
