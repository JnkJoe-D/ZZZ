using System;
using System.Collections.Generic;
using System.Reflection;
using ActionSystem.InputSystem;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>保存配置与脚本重载时报告扩展缺失依赖；不实例化或执行扩展。</summary>
    [InitializeOnLoad]
    public static class InputAccessDependencyValidation
    {
        static InputAccessDependencyValidation() => EditorApplication.delayCall += ReportAll;

        public static List<string> GetWarnings(InputBindingAsset asset)
        {
            var warnings = new List<string>();
            string guid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(asset));
            foreach (var type in TypeCache.GetTypesWithAttribute<InputAccessDependencyAttribute>())
                foreach (InputAccessDependencyAttribute dependency in
                    type.GetCustomAttributes(typeof(InputAccessDependencyAttribute), true))
                {
                    var source = dependency.AccessType.GetCustomAttribute<InputAccessSourceAttribute>();
                    if (source == null || source.AssetGuid != guid) continue;
                    foreach (string name in dependency.Members)
                    {
                        var member = dependency.AccessType.GetProperty(name)?.GetCustomAttribute<InputAccessMemberAttribute>();
                        bool available = false;
                        if (member != null)
                        {
                            if (member.IsEvent)
                            {
                                foreach (var entry in asset.Events)
                                    if (entry != null && entry.EntryId == member.EntryId && entry.Definition != null)
                                    { available = true; break; }
                            }
                            else foreach (var entry in asset.Bindings)
                                if (entry != null && entry.EntryId == member.EntryId &&
                                    InputBindingCapabilities.Analyze(asset, entry).IsValid)
                                { available = true; break; }
                        }
                        if (!available) warnings.Add(type.Name + " 不可用：配置缺少依赖 " + name + "。");
                    }
                }
            return warnings;
        }

        public static void Report(InputBindingAsset asset)
        {
            foreach (string warning in GetWarnings(asset)) Debug.LogWarning("[ActionSystem] " + warning, asset);
        }

        private static void ReportAll()
        {
            foreach (string guid in AssetDatabase.FindAssets("t:InputBindingAsset"))
            {
                var asset = AssetDatabase.LoadAssetAtPath<InputBindingAsset>(AssetDatabase.GUIDToAssetPath(guid));
                if (asset != null && asset.GenerateAccessClass) Report(asset);
            }
        }
    }
}
