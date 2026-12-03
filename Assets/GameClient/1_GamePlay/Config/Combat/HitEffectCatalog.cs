using System;
using System.Collections.Generic;
using UnityEngine;

namespace Game.GamePlay
{
    /// <summary>正式命中效果目录；编辑器和运行时共同使用，不从旧表回退。</summary>
    public sealed class HitEffectCatalog : ScriptableObject
    {
        public const string AssetPath = "Assets/Content/Unity/Settings/HitEffects/HitEffectCatalog.asset";
        [SerializeField] private List<HitEffectAsset> _definitions = new();
        public IReadOnlyList<HitEffectAsset> Definitions => _definitions;

        public Dictionary<int, HitEffectAsset> BuildIndex()
        {
            var index = new Dictionary<int, HitEffectAsset>();
            foreach (var item in _definitions)
            {
                if (item == null || item.Id <= 0)
                    throw new InvalidOperationException("命中效果目录包含空资产或非正数ID。");
                if (!index.TryAdd(item.Id, item))
                    throw new InvalidOperationException($"命中效果ID重复：{item.Id}（{item.name}）。");
            }
            return index;
        }
    }
}
