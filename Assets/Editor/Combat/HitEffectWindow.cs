using System;
using System.IO;
using System.Collections.Generic;
using System.Linq;
using Game.GamePlay;
using UnityEditor;
using UnityEngine;

namespace Game.Editor.Combat
{
    public sealed class HitEffectWindow : EditorWindow
    {
        private string _search = "";
        private string _workspaceId = string.Empty;
        private readonly HashSet<string> _collapsed = new();
        private Vector2 _listScroll, _detailScroll;
        private HitEffectAsset _selected;
        private UnityEditor.Editor _editor;

        [MenuItem("Tools/Combat/命中效果编辑器")]
        public static void ShowWindow() => Open(0);
        public static void Open(int id)
        {
            var window = GetWindow<HitEffectWindow>("命中效果");
            window.minSize = new Vector2(780, 480);
            if (id != 0) window.Select(HitEffectEditorSource.Definitions.FirstOrDefault(item => item.Id == id));
        }
        private void OnEnable() => HitEffectEditorSource.Changed += Repaint;
        private void OnFocus() => HitEffectEditorSource.RefreshWorkspaces();
        private void OnDisable()
        {
            HitEffectEditorSource.Changed -= Repaint;
            if (_editor != null) DestroyImmediate(_editor);
        }
        private void Select(HitEffectAsset asset)
        {
            _selected = asset;
            if (asset != null) _workspaceId = asset.WorkspaceId ?? string.Empty;
            if (_editor != null) DestroyImmediate(_editor);
            _editor = asset == null ? null : UnityEditor.Editor.CreateEditor(asset);
        }
        private void OnGUI()
        {
            var catalog = HitEffectEditorSource.Catalog;
            if (catalog == null) { EditorGUILayout.HelpBox("正式命中效果目录缺失：" + HitEffectCatalog.AssetPath, MessageType.Error); return; }
            using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
            {
                using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                {
                    _search = GUILayout.TextField(_search, EditorStyles.toolbarSearchField, GUILayout.MinWidth(130));
                    if (GUILayout.Button("新建", EditorStyles.toolbarButton, GUILayout.Width(45))) Create(false);
                    using (new EditorGUI.DisabledScope(_selected == null))
                        if (GUILayout.Button("复制", EditorStyles.toolbarButton, GUILayout.Width(45))) Create(true);
                    if (GUILayout.Button("保存", EditorStyles.toolbarButton, GUILayout.Width(45))) Save();
                    if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(45)))
                    { HitEffectEditorSource.RefreshWorkspaces(); HitEffectEditorSource.Invalidate(); }
                    if (GUILayout.Button("目录", EditorStyles.toolbarButton, GUILayout.Width(45))) Selection.activeObject = catalog;
                }
                _workspaceId = HitEffectEditorSource.DrawWorkspaceSelector("新建／复制归属", _workspaceId);
                if (!string.IsNullOrEmpty(HitEffectEditorSource.WorkspaceError))
                    EditorGUILayout.HelpBox("公共工作区读取失败：" + HitEffectEditorSource.WorkspaceError, MessageType.Error);
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (var scroll = new EditorGUILayout.ScrollViewScope(_listScroll, GUILayout.Width(260)))
                    {
                        _listScroll = scroll.scrollPosition;
                        DrawWorkspaceTree();
                    }
                    using (var scroll = new EditorGUILayout.ScrollViewScope(_detailScroll))
                    {
                        _detailScroll = scroll.scrollPosition;
                        if (_selected != null)
                        {
                            if (_editor == null) _editor = UnityEditor.Editor.CreateEditor(_selected);
                            _editor.OnInspectorGUI();
                        }
                        else EditorGUILayout.HelpBox("选择左侧命中效果，或新建一组效果。现有ID会直接关联时间轴与招架配置。", MessageType.Info);
                    }
                }
            }
        }
        private void DrawWorkspaceTree()
        {
            var catalog = HitEffectEditorSource.Workspaces;
            var all = HitEffectEditorSource.Definitions;
            var items = all.Where(item => string.IsNullOrEmpty(_search) ||
                ($"{item.Id} {item.Name} {HitEffectEditorSource.WorkspaceLabel(item.WorkspaceId)}")
                    .IndexOf(_search, StringComparison.OrdinalIgnoreCase) >= 0).ToArray();
            foreach (var category in catalog.Categories)
            {
                var workspaces = catalog.Workspaces.Where(item => item != null && item.Category == category)
                    .OrderBy(item => item.Order).ThenBy(item => item.DisplayName).ToArray();
                if (!string.IsNullOrEmpty(_search) && !workspaces.Any(workspace => items.Any(item => item.WorkspaceId == workspace.Id))) continue;
                if (!Foldout("category:" + category, category)) continue;
                EditorGUI.indentLevel++;
                foreach (var workspace in workspaces)
                {
                    var entries = items.Where(item => item.WorkspaceId == workspace.Id).ToArray();
                    if (!string.IsNullOrEmpty(_search) && entries.Length == 0) continue;
                    if (Foldout("workspace:" + workspace.Id, $"{workspace.DisplayName} ({entries.Length})")) DrawItems(entries);
                }
                EditorGUI.indentLevel--;
            }
            var unassigned = items.Where(item => string.IsNullOrEmpty(item.WorkspaceId)).ToArray();
            if (Foldout("unassigned", $"未归属 ({unassigned.Length})")) DrawItems(unassigned);
            var missing = items.Where(item => !string.IsNullOrEmpty(item.WorkspaceId) &&
                !catalog.Workspaces.Any(workspace => workspace != null && workspace.Id == item.WorkspaceId)).ToArray();
            if (missing.Length > 0 && Foldout("missing", $"失效工作区 ({missing.Length})")) DrawItems(missing);
        }
        private bool Foldout(string key, string label)
        {
            bool expanded = EditorGUILayout.Foldout(!_collapsed.Contains(key), label, true);
            if (expanded) _collapsed.Remove(key); else _collapsed.Add(key);
            return expanded;
        }
        private void DrawItems(IEnumerable<HitEffectAsset> items)
        {
            foreach (var item in items)
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Space((EditorGUI.indentLevel + 1) * 12);
                    if (GUILayout.Toggle(_selected == item, $"{item.Id}  {item.Name}", "Button") && _selected != item) Select(item);
                }
            }
        }

        private void Create(bool copy)
        {
            var catalog = HitEffectEditorSource.Catalog;
            var asset = copy ? Instantiate(_selected) : CreateInstance<HitEffectAsset>();
            int id = HitEffectEditorSource.Definitions.Select(item => item.Id).DefaultIfEmpty(0).Max() + 1;
            using (var data = new SerializedObject(asset))
            {
                data.FindProperty("_id").intValue = id;
                data.FindProperty("_displayName").stringValue = copy ? _selected.Name + " 副本" : "新命中效果";
                data.FindProperty("_workspaceId").stringValue = _workspaceId;
                data.ApplyModifiedPropertiesWithoutUndo();
            }
            Directory.CreateDirectory(HitEffectEditorSource.DefinitionsDirectory);
            AssetDatabase.Refresh();
            string path = AssetDatabase.GenerateUniqueAssetPath($"{HitEffectEditorSource.DefinitionsDirectory}/HitEffect_{id}.asset");
            AssetDatabase.CreateAsset(asset, path);
            Undo.RegisterCreatedObjectUndo(asset, "创建命中效果");
            using (var data = new SerializedObject(catalog))
            {
                var entries = data.FindProperty("_definitions");
                int index = entries.arraySize++;
                entries.GetArrayElementAtIndex(index).objectReferenceValue = asset;
                data.ApplyModifiedProperties();
            }
            AssetDatabase.SaveAssetIfDirty(catalog);
            AssetDatabase.SaveAssetIfDirty(asset);
            HitEffectEditorSource.Invalidate(); Select(asset);
        }
        private static void Save()
        {
            var catalog = HitEffectEditorSource.Catalog;
            try { catalog.BuildIndex(); }
            catch (InvalidOperationException error) { EditorUtility.DisplayDialog("命中效果配置错误", error.Message, "返回修改"); return; }
            foreach (var asset in catalog.Definitions) AssetDatabase.SaveAssetIfDirty(asset);
            AssetDatabase.SaveAssetIfDirty(catalog);
            HitEffectEditorSource.Invalidate();
        }
    }
}
