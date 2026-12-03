using System;
using System.Collections.Generic;
using ActionSystem.InputSystem;
using UnityEditor;
using UnityEngine;
using Object = UnityEngine.Object;

namespace ActionSystem.Editor
{
    /// <summary>仅用于编辑器的按资产上下文；绑定集快照在多个 Inspector 间复用。</summary>
    [InitializeOnLoad]
    public static class InputEditorContext
    {
        public sealed class InputOption
        {
            public InputActionBinding Binding { get; }
            public InputBindingValidation.Entry Validation { get; }
            public bool IsAmbiguous { get; internal set; }
            public InputDefinition Definition => Binding.Definition;
            public bool CanSelect => !IsAmbiguous && Validation.Capabilities.SupportedPhases != InputPhaseMask.None;

            internal InputOption(InputActionBinding binding, InputBindingValidation.Entry validation)
            {
                Binding = binding;
                Validation = validation;
            }

            public bool Supports(InputPhase phase) => !IsAmbiguous && Validation.Capabilities.Supports(phase);
        }

        public sealed class Snapshot
        {
            private readonly Dictionary<InputDefinition, InputOption> _lookup = new();
            private readonly List<InputOption> _options = new();
            public InputBindingAsset Asset { get; }
            public InputBindingValidation Validation { get; }
            public IReadOnlyList<InputOption> Options => _options;

            internal Snapshot(InputBindingAsset asset)
            {
                Asset = asset;
                Validation = InputBindingValidation.Analyze(asset);
                var bindings = asset.Bindings;
                for (int i = 0; i < bindings.Count; i++)
                {
                    var binding = bindings[i];
                    if (binding?.Definition == null) continue;
                    if (_lookup.TryGetValue(binding.Definition, out var duplicate))
                    {
                        duplicate.IsAmbiguous = true;
                        continue;
                    }
                    var option = new InputOption(binding, Validation.Entries[i]);
                    _lookup.Add(binding.Definition, option);
                    _options.Add(option);
                }
            }

            public bool TryGet(InputDefinition definition, out InputOption option)
            {
                if (definition != null) return _lookup.TryGetValue(definition, out option);
                option = null;
                return false;
            }
        }

        private sealed class Selection
        {
            public string AssetGuid;
            public InputBindingAsset Asset;
        }

        private static readonly Dictionary<int, Selection> Selections = new();
        private static readonly Dictionary<InputBindingAsset, Snapshot> Snapshots = new();
        public static event Action Changed;

        static InputEditorContext()
        {
            Undo.undoRedoPerformed += InvalidateAll;
            EditorApplication.projectChanged += InvalidateAll;
        }

        private static Selection GetSelection(Object owner)
        {
            int id = owner.GetInstanceID();
            if (Selections.TryGetValue(id, out var selection)) return selection;
            string ownerGuid = AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(owner));
            selection = new Selection
            {
                AssetGuid = ownerGuid,
                Asset = ActionInputEditorSettings.instance.GetAssetOverride(ownerGuid)
            };
            Selections.Add(id, selection);
            return selection;
        }

        public static Snapshot Get(Object owner)
        {
            if (owner == null) return null;
            var selection = GetSelection(owner);
            var asset = selection.Asset != null ? selection.Asset : ActionInputEditorSettings.instance.DefaultBindings;
            if (asset == null) return null;
            if (!Snapshots.TryGetValue(asset, out var snapshot))
                Snapshots.Add(asset, snapshot = new Snapshot(asset));
            return snapshot;
        }

        public static void DrawSelector(Object owner)
        {
            var selection = GetSelection(owner);
            var effective = selection.Asset != null ? selection.Asset : ActionInputEditorSettings.instance.DefaultBindings;
            bool overridden = selection.Asset != null;
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    var asset = (InputBindingAsset)EditorGUILayout.ObjectField(
                        new GUIContent("输入绑定集", "默认继承 Settings 引用的 ActionSystemConfig；另选资产即覆盖，清空或恢复默认即继续继承。只影响编辑器选项。"),
                        effective, typeof(InputBindingAsset), false);
                    if (asset != effective)
                    {
                        if (string.IsNullOrEmpty(selection.AssetGuid))
                            Debug.LogWarning("[ActionSystem] 请先保存动作或路由集，再设置独立的编辑绑定集。", owner);
                        else
                        {
                            ActionInputEditorSettings.instance.SetAssetOverride(selection.AssetGuid, asset);
                            selection.Asset = asset;
                            Changed?.Invoke();
                            // 下个绘制周期统一采用新上下文，避免同一帧混用来源。
                            GUIUtility.ExitGUI();
                        }
                    }
                    using (new EditorGUI.DisabledScope(!overridden))
                        if (GUILayout.Button("恢复默认", GUILayout.Width(76f)))
                        {
                            ActionInputEditorSettings.instance.SetAssetOverride(selection.AssetGuid, null);
                            selection.Asset = null;
                            Changed?.Invoke();
                            GUIUtility.ExitGUI();
                        }
                    using (new EditorGUI.DisabledScope(effective == null))
                    {
                        if (GUILayout.Button("编辑", GUILayout.Width(44f))) ActionInputEditorWindow.Open(effective);
                        if (GUILayout.Button("刷新", GUILayout.Width(44f))) Invalidate(effective);
                    }
                    if (GUILayout.Button("Settings", GUILayout.Width(64f))) ActionInputEditorWindow.OpenSettings();
                }
                var config = ActionInputEditorSettings.instance.SystemConfig;
                string source = config != null ? "来源：系统配置 " + AssetDatabase.GetAssetPath(config) : "来源：尚未选择系统配置（输入窗口 Settings）。";
                EditorGUILayout.LabelField(overridden ? "来源：当前资产覆盖（随项目保存）。" : source, EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField("覆盖仅筛选编辑选项；运行时由 Host 的当前输入集决定响应。Host 应引用 Settings 中同一份系统配置。", EditorStyles.wordWrappedMiniLabel);
                var snapshot = Get(owner);
                if (snapshot == null)
                    EditorGUILayout.HelpBox("在 Settings 选择系统配置并设置默认输入集，或为当前资产选择独立编辑覆盖。", MessageType.Info);
                else
                    foreach (string error in snapshot.Validation.Errors) EditorGUILayout.HelpBox(error, MessageType.Warning);
            }
        }

        /// <summary>项目默认值或编辑设置改变时，使已打开的 Inspector 立即更新。</summary>
        internal static void SettingsChanged() => InvalidateAll();

        public static void Invalidate(InputBindingAsset asset)
        {
            if (asset != null) Snapshots.Remove(asset);
            Changed?.Invoke();
        }

        private static void InvalidateAll()
        {
            Selections.Clear();
            Snapshots.Clear();
            Changed?.Invoke();
        }
    }
}
