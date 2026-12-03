using System;
using System.Collections.Generic;
using System.IO;
using ActionSystem.Editor.Workbench;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    [Serializable]
    public sealed class ActionSourceItem
    {
        public int Id;
        public string Name;
        public string Category;
        public string Description;

        public ActionSourceItem(int id, string name, string category = null, string description = null)
        {
            Id = id;
            Name = name;
            Category = category ?? string.Empty;
            Description = description ?? string.Empty;
        }
    }

    /// <summary>
    /// 通用动作数据源契约：
    /// 彻底业务解耦，仅需提供条目 ID 与条目名称 Name 用于与 Action 资产匹配。
    /// 支持 JSON、SO、配置表或任意外部适配器。
    /// </summary>
    public interface IActionContentSource
    {
        string Id { get; }
        string DisplayName { get; }
        IReadOnlyList<ActionSourceItem> GetItems(WorkspaceDefinition workspace);
    }

    /// <summary>SO 来源实现 ReadAllItems；基类按 Name 的首段角色前缀统一建立查询索引。</summary>
    public abstract class ActionContentSourceAsset : ScriptableObject, IActionContentSource
    {
        public string Id => AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(this));
        public virtual string DisplayName => name;
        [NonSerialized] private ActionContentRoleIndex _roleIndex;

        public IReadOnlyList<ActionSourceItem> GetItems(WorkspaceDefinition workspace)
        {
            RefreshSource();
            _roleIndex ??= new ActionContentRoleIndex(ReadAllItems());
            return _roleIndex.GetItems(workspace);
        }

        protected abstract IReadOnlyList<ActionSourceItem> ReadAllItems();
        protected virtual void RefreshSource() { }

        /// <summary>代码修改数据后调用；Inspector 修改会自动失效，下次查询重建。</summary>
        public void InvalidateIndex() => _roleIndex = null;
        protected virtual void OnValidate() => InvalidateIndex();

        [ContextMenu("重建角色动作索引")]
        private void RebuildRoleIndex()
        {
            InvalidateIndex();
            var items = GetItems(null);
            Debug.Log($"[ActionSystem] {DisplayName}：已重建 {items.Count} 条动作数据的角色索引。", this);
        }
    }

    /// <summary>
    /// 通用 ScriptableObject 数据表资产：
    /// 可在 Project 右键菜单直接创建，支持在 Inspector 中编辑任意 Id/Name 动作数据源。
    /// </summary>
    [CreateAssetMenu(menuName = "ActionSystem/通用动作数据源资产 (SO)", fileName = "ActionContentTable")]
    public class ActionContentTableSO : ActionContentSourceAsset
    {
        [Tooltip("数据源显示名称")]
        public string SourceDisplayName = "通用动作数据源";

        [Tooltip("动作数据源项列表；Name 使用 角色名_动作名，如 Ellen_Attack。")]
        public List<ActionSourceItem> Items = new();

        public override string DisplayName => string.IsNullOrEmpty(SourceDisplayName) ? name : SourceDisplayName;

        protected override IReadOnlyList<ActionSourceItem> ReadAllItems()
        {
            return Items ?? (IReadOnlyList<ActionSourceItem>)Array.Empty<ActionSourceItem>();
        }
    }

    /// <summary>
    /// 通用 JSON 文件数据源：
    /// 读取指定路径下的 JSON 数组（只需包含 "id" 和 "name" 字段）。
    /// </summary>
    public sealed class GenericJsonContentSource : IActionContentSource
    {
#pragma warning disable 0649
        [Serializable]
        private class JsonItem
        {
            public int id;
            public int Id;
            public int ID;
            public string name;
            public string Name;
            public string category;
            public string Category;
            public string desc;
            public string description;
            public string Description;
        }

        public string Id { get; }
        public string DisplayName { get; }
        public string FilePath { get; set; }

        public GenericJsonContentSource(string id, string displayName, string filePath)
        {
            Id = id;
            DisplayName = displayName;
            FilePath = filePath;
        }

        private readonly JsonActionContentCache _cache = new();
        private ActionContentRoleIndex _roleIndex;

        public IReadOnlyList<ActionSourceItem> GetItems(WorkspaceDefinition workspace)
        {
            if (_cache.Refresh(FilePath)) _roleIndex = null;
            _roleIndex ??= new ActionContentRoleIndex(_cache.Items);
            return _roleIndex.GetItems(workspace);
        }

        public void InvalidateIndex()
        {
            _cache.Invalidate();
            _roleIndex = null;
        }

        internal static IReadOnlyList<ActionSourceItem> ReadFile(string filePath)
        {
            try
            {
                string json = File.ReadAllText(filePath, new System.Text.UTF8Encoding(false, true));
                if (string.IsNullOrWhiteSpace(json)) return Array.Empty<ActionSourceItem>();

                // 支持顶层数组包装
                string wrapped = json.Trim();
                if (wrapped.StartsWith("[")) wrapped = "{\"items\":" + wrapped + "}";

                var wrapper = JsonUtility.FromJson<JsonWrapper>(wrapped);
                if (wrapper?.items == null) return Array.Empty<ActionSourceItem>();

                var results = new List<ActionSourceItem>(wrapper.items.Length);
                foreach (var item in wrapper.items)
                {
                    if (item == null) continue;
                    int id = item.Id != 0 ? item.Id : (item.id != 0 ? item.id : item.ID);
                    string name = !string.IsNullOrEmpty(item.Name) ? item.Name : item.name;
                    string cat = !string.IsNullOrEmpty(item.Category) ? item.Category : item.category;
                    string desc = !string.IsNullOrEmpty(item.Description) ? item.Description :
                        (!string.IsNullOrEmpty(item.desc) ? item.desc : item.description);

                    if (!string.IsNullOrEmpty(name))
                    {
                        results.Add(new ActionSourceItem(id, name, cat, desc));
                    }
                }
                return results;
            }
            catch (Exception ex)
            {
                Debug.LogWarning($"[ActionSystem] 读取 JSON 数据源失败: {filePath}, error: {ex.Message}");
                return Array.Empty<ActionSourceItem>();
            }
        }

        [Serializable]
        private class JsonWrapper
        {
            public JsonItem[] items;
        }
#pragma warning restore 0649
    }

    /// <summary>每个来源独立的快照：全表只分组一次，工作区查询仅按角色键取列表。</summary>
    internal sealed class ActionContentRoleIndex
    {
        private readonly IReadOnlyList<ActionSourceItem> _allItems;
        private readonly Dictionary<string, IReadOnlyList<ActionSourceItem>> _byRole = new(StringComparer.OrdinalIgnoreCase);

        public ActionContentRoleIndex(IReadOnlyList<ActionSourceItem> items)
        {
            var allItems = new List<ActionSourceItem>(items ?? Array.Empty<ActionSourceItem>());
            _allItems = allItems.AsReadOnly();
            var groups = new Dictionary<string, List<ActionSourceItem>>(StringComparer.OrdinalIgnoreCase);
            foreach (var item in allItems)
            {
                string name = item?.Name;
                int separator = name?.IndexOf('_') ?? -1;
                if (separator <= 0 || separator == name.Length - 1) continue;
                string role = name.Substring(0, separator);
                if (!groups.TryGetValue(role, out var group))
                    groups.Add(role, group = new List<ActionSourceItem>());
                group.Add(item);
            }
            foreach (var group in groups) _byRole.Add(group.Key, group.Value.AsReadOnly());
        }

        public IReadOnlyList<ActionSourceItem> GetItems(WorkspaceDefinition workspace)
        {
            if (workspace == null) return _allItems;
            string role = ActionWorkbenchSettings.WorkspaceName(workspace);
            return _byRole.TryGetValue(role, out var items) ? items : Array.Empty<ActionSourceItem>();
        }
    }

    /// <summary>文件未变时不读取/解析 JSON；角色索引由调用方持有。</summary>
    internal sealed class JsonActionContentCache
    {
        private string _path;
        private long _writeTime;
        private long _length;
        private bool _exists;
        private bool _initialized;
        private IReadOnlyList<ActionSourceItem> _items;

        public IReadOnlyList<ActionSourceItem> Items => _items ??=
            _exists ? GenericJsonContentSource.ReadFile(_path) : Array.Empty<ActionSourceItem>();

        public bool Refresh(string path)
        {
            var file = string.IsNullOrEmpty(path) ? null : new FileInfo(path);
            bool exists = file != null && file.Exists;
            long writeTime = exists ? file.LastWriteTimeUtc.Ticks : 0;
            long length = exists ? file.Length : 0;
            if (_initialized && _path == path && _exists == exists && _writeTime == writeTime && _length == length)
                return false;

            _path = path;
            _exists = exists;
            _writeTime = writeTime;
            _length = length;
            _initialized = true;
            _items = null;
            return true;
        }

        public void Invalidate()
        {
            _initialized = false;
            _items = null;
        }
    }

    public static class ActionContentSources
    {
        private static readonly Dictionary<string, IActionContentSource> Registered = new(StringComparer.Ordinal);
        public static void Register(IActionContentSource source) => Registered[source.Id] = source;
        public static void Unregister(string id) => Registered.Remove(id);
        public static IEnumerable<IActionContentSource> All => Registered.Values;
    }
}

