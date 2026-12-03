using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ActionSystem.InputSystem;
using UnityEditor;

namespace ActionSystem.Editor
{
    /// <summary>仅在打开“纳入已有”时检索；所属关系来自绑定引用，允许同一定义被多个集合共享。</summary>
    internal static class InputDefinitionCatalog
    {
        public static IReadOnlyList<SelectionPopupPage> BuildPages(string root, InputBindingAsset current)
        {
            var all = new List<SelectionPopupItem>();
            var unassigned = new List<SelectionPopupItem>();
            var pages = new List<SelectionPopupPage> { new("全部", all), new("未纳入绑定集", unassigned) };
            if (!AssetDatabase.IsValidFolder(root)) return pages;

            var definitions = AssetDatabase.FindAssets("t:InputDefinition", new[] { root })
                .Select(AssetDatabase.GUIDToAssetPath).OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(AssetDatabase.LoadAssetAtPath<InputDefinition>).Where(item => item != null).ToList();
            var owners = definitions.ToDictionary(item => item, _ => new List<InputBindingAsset>());
            // 定义仅取配置根目录；所属绑定集需按真实引用查找，不能因其位于根目录外而误标为未绑定。
            var profiles = AssetDatabase.FindAssets("t:InputBindingAsset").Select(AssetDatabase.GUIDToAssetPath)
                .OrderBy(path => path, StringComparer.OrdinalIgnoreCase)
                .Select(AssetDatabase.LoadAssetAtPath<InputBindingAsset>).Where(item => item != null).ToList();
            foreach (var profile in profiles)
                foreach (var binding in profile.Bindings)
                    if (binding?.Definition != null && owners.TryGetValue(binding.Definition, out var list) && !list.Contains(profile))
                        list.Add(profile);

            var items = new Dictionary<InputDefinition, SelectionPopupItem>();
            foreach (var definition in definitions)
            {
                string path = AssetDatabase.GetAssetPath(definition);
                var assigned = owners[definition];
                bool exists = assigned.Contains(current);
                string names = assigned.Count == 0 ? "未纳入任何绑定集" : string.Join("、", assigned.Select(item => item.name));
                string title = string.IsNullOrWhiteSpace(definition.SemanticName) ? definition.name : definition.SemanticName;
                var item = new SelectionPopupItem(title, definition, path,
                    exists ? "已纳入当前" : assigned.Count > 1 ? "共享 · " + definition.ValueKind : definition.ValueKind.ToString(),
                    searchText: title + " " + definition.name + " " + path + " " + names,
                    isDisabled: exists, tooltip: path + "\n所属绑定集：" + names);
                items.Add(definition, item);
                all.Add(item);
                if (assigned.Count == 0) unassigned.Add(item);
            }
            foreach (var profile in profiles)
            {
                var group = definitions.Where(item => owners[item].Contains(profile)).Select(item => items[item]).ToList();
                if (group.Count == 0) continue;
                string label = profile.name;
                if (profiles.Count(item => item.name == profile.name) > 1)
                    label += " · " + Path.GetDirectoryName(AssetDatabase.GetAssetPath(profile))?.Replace('\\', '/');
                pages.Add(new SelectionPopupPage(label, group, group.Count.ToString()));
            }
            return pages;
        }
    }
}
