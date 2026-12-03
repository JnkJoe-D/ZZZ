using System;
using System.Collections.Generic;
using ATEditor;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    /// <summary>在既有 Inspector 中导航工作区；只在打开、时间轴变更或手动刷新时读取归属。</summary>
    internal sealed class ActionWorkspaceNavigation
    {
        private IActionWorkspaceSource _source;
        private UnityEngine.Object _owner;
        private ActionTimeline _timeline;
        private ActionWorkspace _workspace;

        public void Draw(UnityEngine.Object owner)
        {
            var source = ActionEditorSources.WorkspaceSource;
            var action = owner as ActionConfigAsset;
            if (!ReferenceEquals(_source, source) || _owner != owner || _timeline != action?.Timeline)
                Refresh(owner, source);

            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    string label = action == null ? "共享路由集 · 使用方导航" :
                        _workspace == null ? "工作区：未归属" : $"工作区：{_workspace.Category} / {_workspace.DisplayName}";
                    EditorGUILayout.LabelField(label, EditorStyles.miniBoldLabel);
                    if (GUILayout.Button(new GUIContent("刷新", "重读工作区归属及窗口选项"),
                        EditorStyles.miniButton, GUILayout.Width(44f)))
                    {
                        Refresh(owner, source);
                        ActionEditorSources.InvalidateRouteWindows(owner);
                    }
                }
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button(action == null ? "查看使用动作" : "浏览工作区动作", EditorStyles.miniButtonLeft))
                        OpenActionPicker(GUILayoutUtility.GetLastRect(), owner, source);
                    if (GUILayout.Button("管理工作区", EditorStyles.miniButtonRight)) source.OpenWorkspaceManager();
                }
            }
        }

        private void Refresh(UnityEngine.Object owner, IActionWorkspaceSource source)
        {
            _source = source;
            _owner = owner;
            _timeline = (owner as ActionConfigAsset)?.Timeline;
            _workspace = owner is ActionConfigAsset action ? source.InferWorkspace(action) : null;
        }

        private static void OpenActionPicker(Rect rect, UnityEngine.Object owner, IActionWorkspaceSource source)
        {
            // 按钮点击时才扫描一次；重绘、搜索和页签切换只读取本次快照。
            var workspaces = source.GetWorkspaces();
            var all = new List<SelectionPopupItem>();
            var groups = new Dictionary<string, List<SelectionPopupItem>>(StringComparer.OrdinalIgnoreCase);
            var unassigned = new List<SelectionPopupItem>();
            foreach (var action in source.GetActions(null))
            {
                if (action == null || owner is ActionRouteSetAsset set &&
                    (action.RouteSets == null || !action.RouteSets.Contains(set))) continue;
                string path = AssetDatabase.GetAssetPath(action);
                string displayName = string.IsNullOrWhiteSpace(action.DisplayName) ? action.name : action.DisplayName;
                var item = new SelectionPopupItem($"{displayName}  ·  {path}", action, $"{displayName} {action.name} {path}");
                all.Add(item);
                string id = source.InferWorkspace(action)?.Id;
                if (string.IsNullOrEmpty(id)) unassigned.Add(item);
                else
                {
                    if (!groups.TryGetValue(id, out var items)) groups[id] = items = new List<SelectionPopupItem>();
                    items.Add(item);
                }
            }
            var pages = new List<SelectionPopupPage> { new SelectionPopupPage("全部", all) };
            foreach (var workspace in workspaces)
                if (workspace != null && !string.IsNullOrEmpty(workspace.Id) &&
                    groups.TryGetValue(workspace.Id, out var items))
                    pages.Add(new SelectionPopupPage($"{workspace.Category} / {workspace.DisplayName}", items));
            if (unassigned.Count > 0) pages.Add(new SelectionPopupPage("未归属", unassigned));
            PopupWindow.Show(rect, new SelectionPopup(pages, item =>
            {
                if (item.Value is ActionConfigAsset selected)
                {
                    Selection.activeObject = selected;
                    EditorGUIUtility.PingObject(selected);
                }
            }, owner));
        }
    }
}
