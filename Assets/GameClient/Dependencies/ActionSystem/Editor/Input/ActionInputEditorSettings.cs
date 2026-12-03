using System;
using System.Collections.Generic;
using System.IO;
using ActionSystem.InputSystem;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>输入资产制作目录与路由编辑上下文；不参与运行时绑定，也不移动已有资产。</summary>
    [FilePath("ProjectSettings/ActionSystemInput.asset", FilePathAttribute.Location.ProjectFolder)]
    public sealed class ActionInputEditorSettings : ScriptableSingleton<ActionInputEditorSettings>
    {
        [Serializable]
        private sealed class AssetBindingOverride
        {
            public string AssetGuid;
            public InputBindingAsset Bindings;
        }

        [SerializeField] private ActionSystemConfig _systemConfig;
        // 保留旧字段以读取既有设置；迁移完成后清空，不再作为默认值的第二来源。
        [SerializeField, HideInInspector] private InputBindingAsset _defaultBindings;
        [SerializeField] private List<AssetBindingOverride> _assetOverrides = new();
        [SerializeField] private string _configurationRoot = "Assets/ActionSystemInputs";
        [SerializeField] private string _definitionSubdirectory = "Definitions";
        [SerializeField] private string _generatedCodeRoot = "Assets/Generated/ActionSystem/Input";

        public ActionSystemConfig SystemConfig => _systemConfig;
        public InputBindingAsset DefaultBindings => _systemConfig != null ? _systemConfig.DefaultInputBindings : null;
        internal bool HasLegacyDefault => _defaultBindings != null;
        public string ConfigurationRoot => Normalize(_configurationRoot);
        public string DefinitionSubdirectory => Normalize(_definitionSubdirectory);
        public string GeneratedCodeRoot => Normalize(_generatedCodeRoot);

        public string GetError()
        {
            if (!IsAssetDirectory(ConfigurationRoot)) return "配置根目录必须是 Assets 内的有效目录。";
            if (!IsRelativeDirectory(DefinitionSubdirectory)) return "定义子目录必须是有效的相对目录，不能包含 .. 或绝对路径。";
            if (!IsAssetDirectory(GeneratedCodeRoot)) return "代码输出根目录必须是 Assets 内的有效目录。";
            return null;
        }

        public void SaveSettings() => Save(true);

        internal ActionSystemConfig CreateSystemConfig()
        {
            string error = GetError();
            if (error != null) throw new InvalidOperationException(error);
            EnsureDirectory(ConfigurationRoot);
            string path = AssetDatabase.GenerateUniqueAssetPath(ConfigurationRoot + "/ActionSystemConfig.asset");
            var config = CreateInstance<ActionSystemConfig>();
            using (var serialized = new SerializedObject(config))
            {
                serialized.FindProperty("_defaultInputBindings").objectReferenceValue = _defaultBindings;
                serialized.ApplyModifiedPropertiesWithoutUndo();
            }
            AssetDatabase.CreateAsset(config, path);
            AssetDatabase.SaveAssetIfDirty(config);
            Undo.RecordObject(this, "选择 ActionSystem 系统配置");
            _systemConfig = config;
            _defaultBindings = null;
            SaveSettings();
            return config;
        }

        internal void MigrateLegacyDefault()
        {
            if (_defaultBindings == null) return;
            if (_systemConfig == null) { CreateSystemConfig(); return; }
            if (_systemConfig.DefaultInputBindings != null && _systemConfig.DefaultInputBindings != _defaultBindings)
                throw new InvalidOperationException("系统配置已有不同的默认输入集，未覆盖。可点击“创建系统配置并迁移旧默认”保留旧值。");
            using (var serialized = new SerializedObject(_systemConfig))
            {
                serialized.FindProperty("_defaultInputBindings").objectReferenceValue = _defaultBindings;
                serialized.ApplyModifiedProperties();
            }
            AssetDatabase.SaveAssetIfDirty(_systemConfig);
            Undo.RecordObject(this, "迁移旧默认输入集");
            _defaultBindings = null;
        }

        internal InputBindingAsset GetAssetOverride(string assetGuid)
        {
            if (string.IsNullOrEmpty(assetGuid)) return null;
            return _assetOverrides.Find(item => item.AssetGuid == assetGuid)?.Bindings;
        }

        internal void SetAssetOverride(string assetGuid, InputBindingAsset bindings)
        {
            if (string.IsNullOrEmpty(assetGuid))
                throw new InvalidOperationException("请先保存动作或路由集，再设置独立的编辑绑定集。");
            var entry = _assetOverrides.Find(item => item.AssetGuid == assetGuid);
            if (bindings == null) _assetOverrides.RemoveAll(item => item.AssetGuid == assetGuid);
            else if (entry == null) _assetOverrides.Add(new AssetBindingOverride { AssetGuid = assetGuid, Bindings = bindings });
            else entry.Bindings = bindings;
            SaveSettings();
        }

        public string GetDefinitionDirectory(InputBindingAsset asset)
        {
            string directory = Path.GetDirectoryName(AssetDatabase.GetAssetPath(asset))?.Replace('\\', '/');
            if (!IsAssetDirectory(directory)) throw new InvalidOperationException("请先将绑定集保存为 Assets 内的资产。");
            if (!IsRelativeDirectory(DefinitionSubdirectory)) throw new InvalidOperationException("请在 Settings 中修正定义子目录。");
            return directory + "/" + DefinitionSubdirectory;
        }

        internal static void ValidateName(string name)
        {
            if (string.IsNullOrWhiteSpace(name) || name != name.Trim() || name == "." || name == ".." ||
                name.EndsWith(".", StringComparison.Ordinal) || name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
                name.IndexOf('/') >= 0 || name.IndexOf('\\') >= 0 || name.EndsWith(".asset", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("请输入有效名称，不包含路径、首尾空格或 .asset 扩展名。");
        }

        internal static void EnsureDirectory(string path)
        {
            if (!IsAssetDirectory(path)) throw new ArgumentException("目录必须位于 Assets 内：" + path);
            string[] parts = path.Split('/');
            string parent = "Assets";
            for (int i = 1; i < parts.Length; i++)
            {
                string child = parent + "/" + parts[i];
                if (!AssetDatabase.IsValidFolder(child) && string.IsNullOrEmpty(AssetDatabase.CreateFolder(parent, parts[i])))
                    throw new IOException("无法创建目录：" + child);
                parent = child;
            }
        }

        private static string Normalize(string path) => (path ?? string.Empty).Trim().Replace('\\', '/').TrimEnd('/');
        private static bool IsAssetDirectory(string path) => !string.IsNullOrEmpty(path) &&
            (path == "Assets" || path.StartsWith("Assets/", StringComparison.Ordinal)) && IsRelativeDirectory(path);

        private static bool IsRelativeDirectory(string path)
        {
            if (string.IsNullOrWhiteSpace(path)) return false;
            foreach (string part in path.Split('/'))
                if (string.IsNullOrWhiteSpace(part) || part != part.Trim() || part == "." || part == ".." ||
                    part.EndsWith(".", StringComparison.Ordinal) || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
                    return false;
            return true;
        }
    }
}
