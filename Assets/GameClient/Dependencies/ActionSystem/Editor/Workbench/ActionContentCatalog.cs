using System.Collections.Generic;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>可直接由 Inspector/Odin 编辑的数据源，不依赖 Excel 或 Luban。</summary>
    [CreateAssetMenu(fileName = "ActionContent", menuName = "Action System/Editor/Content Catalog")]
    public sealed class ActionContentCatalog : ActionContentSourceAsset
    {
        [SerializeField] private List<ActionSourceItem> _items = new();
        protected override IReadOnlyList<ActionSourceItem> ReadAllItems() => _items;
    }
}
