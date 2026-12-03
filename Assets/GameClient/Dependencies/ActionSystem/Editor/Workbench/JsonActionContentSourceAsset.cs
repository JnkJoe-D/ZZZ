using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>SO 只引用 JSON，不复制条目；沿用现有读取器，供工作区直接绑定。</summary>
    [CreateAssetMenu(menuName = "ActionSystem/JSON 动作数据源 (SO)", fileName = "JsonActionContentSource")]
    public sealed class JsonActionContentSourceAsset : ActionContentSourceAsset
    {
        [SerializeField, Tooltip("可选显示名称；留空使用本资产名称。")]
        private string _displayName;
        [SerializeField, Tooltip("拖入项目中的 JSON 文件。支持顶层数组或 { items: [...] }；ID 字段为 id/Id/ID，名称字段为 name/Name。")]
        private TextAsset _jsonFile;

        [NonSerialized] private JsonActionContentCache _cache;

        public override string DisplayName => string.IsNullOrWhiteSpace(_displayName) ? name : _displayName;

        protected override void RefreshSource()
        {
            _cache ??= new JsonActionContentCache();
            string path = _jsonFile != null ? AssetDatabase.GetAssetPath(_jsonFile) : null;
            if (_cache.Refresh(path)) InvalidateIndex();
        }

        protected override IReadOnlyList<ActionSourceItem> ReadAllItems() => _cache.Items;

        protected override void OnValidate()
        {
            base.OnValidate();
            _cache?.Invalidate();
        }

        [ContextMenu("刷新 JSON 数据")]
        private void RefreshJsonData()
        {
            _cache?.Invalidate();
            InvalidateIndex();
            var items = GetItems(null);
            Debug.Log($"[ActionSystem] {DisplayName}：读取 {items.Count} 条 JSON 动作数据并重建角色索引。", this);
        }
    }
}
