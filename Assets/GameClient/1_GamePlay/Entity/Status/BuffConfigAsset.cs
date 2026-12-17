using System;
using System.Collections.Generic;
using ATEditor;
using UnityEngine;

namespace Game.GamePlay
{
    [CreateAssetMenu(menuName = "战斗/完整 Buff 配置", fileName = "BuffConfig")]
    public sealed class BuffConfigAsset : ScriptableObject
    {
        [Min(1), InspectorName("完整配置 ID")] public int configId;
        [InspectorName("显示名称")] public string displayName;
        [Min(1), InspectorName("底层逻辑 Buff")] public int logicBuffId;
        [Min(0), Tooltip("0 按完整配置独立叠加。相同正数组内不同配置互相替换。")]
        [InspectorName("互斥组")] public int exclusiveGroup;
        [InspectorName("跟随实例的视觉效果")] public CharacterVisualProfile[] visuals = Array.Empty<CharacterVisualProfile>();

        [InspectorName("附加极限视界（怪物减速）")] public bool scaleMonsters;
        [Range(.001f, 1), InspectorName("怪物时间倍率")] public float monsterScale = .1f;
        [InspectorName("平滑恢复")] public bool smoothRecover = true;

        public const string Folder = "CombatBuffs";
#if UNITY_EDITOR
        private void OnValidate() => Invalidate();
#endif
        private static Dictionary<int, BuffConfigAsset> _catalog;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        public static void Invalidate() => _catalog = null;

        public static BuffConfigAsset Find(int id)
        {
            if (_catalog == null)
            {
                var catalog = new Dictionary<int, BuffConfigAsset>();
                foreach (var item in Resources.LoadAll<BuffConfigAsset>(Folder))
                {
                    if (item.configId <= 0) continue;
                    if (catalog.ContainsKey(item.configId))
                    {
                        Debug.LogError($"重复的完整 Buff 配置 ID {item.configId}，已禁用该 ID。", item);
                        catalog[item.configId] = null;
                    }
                    else catalog.Add(item.configId, item);
                }
                _catalog = catalog;
            }
            return _catalog.TryGetValue(id, out var config) ? config : null;
        }

        public VisualGroup PlayVisuals(GameObject owner)
        {
            if (!owner || visuals == null || visuals.Length == 0) return null;
            var group = new VisualGroup();
            foreach (var visual in visuals)
            {
                if (!visual) continue;
                try { group.Handles.Add(visual.Play(owner)); }
                catch (Exception e) { Debug.LogException(e, owner); }
            }
            return group;
        }

        public sealed class VisualGroup : IDisposable
        {
            internal readonly List<IDisposable> Handles = new();
            public void Sample(float age, float duration)
            {
                foreach (var handle in Handles)
                    if (handle is CharacterOutlineController.Handle outline) outline.Sample(age, duration);
            }

            public void Dispose()
            {
                foreach (var handle in Handles)
                {
                    try { handle?.Dispose(); }
                    catch (Exception e) { Debug.LogException(e); }
                }
                Handles.Clear();
            }
        }
    }
}
