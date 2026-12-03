using System;
using System.Linq;
using ActionSystem.Editor.Workbench;
using Game.GamePlay;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Combat
{
    [InitializeOnLoad]
    public static class HitEffectEditorSource
    {
        public const string DefinitionsDirectory = "Assets/Content/Unity/Settings/HitEffects/Definitions";
        public static event Action Changed;
        private static HitEffectAsset[] _definitions;
        private static WorkspaceCatalog _workspaces;
        public static string WorkspaceError { get; private set; }
        public static WorkspaceCatalog Workspaces
        {
            get
            {
                if (_workspaces == null) RefreshWorkspaces();
                return _workspaces;
            }
        }

        public static void RefreshWorkspaces()
        {
            try { _workspaces = WorkspaceStore.Load(); WorkspaceError = null; }
            catch (Exception error) { _workspaces = new WorkspaceCatalog(); WorkspaceError = error.Message; }
            Changed?.Invoke();
        }

        public static string WorkspaceLabel(string id)
        {
            if (string.IsNullOrEmpty(id)) return "未归属";
            var workspace = Workspaces.Workspaces.FirstOrDefault(item => item != null && item.Id == id);
            return workspace == null ? $"失效工作区 ({id})" : $"{workspace.Category}/{workspace.DisplayName}";
        }

        public static string DrawWorkspaceSelector(string label, string id)
        {
            id ??= string.Empty;
            var items = Workspaces.Workspaces.Where(item => item != null).OrderBy(item => item.Category)
                .ThenBy(item => item.Order).ThenBy(item => item.DisplayName).ToArray();
            var names = new[] { "未归属" }.Concat(items.Select(item => $"{item.Category}/{item.DisplayName}")).ToArray();
            var ids = new[] { string.Empty }.Concat(items.Select(item => item.Id)).ToArray();
            int index = Array.IndexOf(ids, id);
            if (index < 0)
            {
                names = names.Concat(new[] { $"失效工作区 ({id})" }).ToArray();
                ids = ids.Concat(new[] { id }).ToArray();
                index = ids.Length - 1;
            }
            return ids[EditorGUILayout.Popup(label, index, names)];
        }
        public static HitEffectCatalog Catalog => AssetDatabase.LoadAssetAtPath<HitEffectCatalog>(HitEffectCatalog.AssetPath);
        public static HitEffectAsset[] Definitions => _definitions ??= Catalog == null
            ? Array.Empty<HitEffectAsset>() : Catalog.Definitions.Where(item => item != null).OrderBy(item => item.Id).ToArray();

        static HitEffectEditorSource()
        {
            EditorApplication.projectChanged += Invalidate;
            WorkspaceStore.Changed += RefreshWorkspaces;
            Undo.undoRedoPerformed += Invalidate;
            ATEditor.Editor.ActionInspectorBase.HitEffectSelector = DrawSelector;
        }
        public static void Invalidate() { _definitions = null; Changed?.Invoke(); }
        public static int DrawSelector(string label, int value)
        {
            var items = Definitions;
            var names = new[] { "无效果 (0)" }.Concat(items.Select(item => $"{WorkspaceLabel(item.WorkspaceId)}/{item.Id}  {item.Name}")).ToArray();
            var ids = new[] { 0 }.Concat(items.Select(item => item.Id)).ToArray();
            int index = Array.IndexOf(ids, value);
            if (index < 0)
            {
                names = names.Concat(new[] { $"缺失引用 ({value})" }).ToArray();
                ids = ids.Concat(new[] { value }).ToArray();
                index = ids.Length - 1;
            }
            using (new EditorGUILayout.HorizontalScope())
            {
                int selected = EditorGUILayout.Popup(label, index, names);
                if (GUILayout.Button("编辑", GUILayout.Width(40))) HitEffectWindow.Open(value);
                return ids[selected];
            }
        }
    }
}
