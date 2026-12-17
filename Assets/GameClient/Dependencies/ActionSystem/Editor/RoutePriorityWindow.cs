using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;
using static ActionSystem.Editor.RoutePriorityService;

namespace ActionSystem.Editor
{
    /// <summary>按动作展开实际引用的路由集。排序仅用于显示，修改直接落到原始资产。</summary>
    internal sealed class RoutePriorityWindow : EditorWindow
    {
        [SerializeField] private ScriptableObject _selected;
        [SerializeField] private string _folder, _query = "", _assetQuery = "";
        [SerializeField] private bool _overview;
        [SerializeField] private bool _byPriority = true, _onlyMismatch;
        private readonly List<Row> _rows = new();
        private readonly List<ScriptableObject> _assets = new();
        private readonly Dictionary<ActionRouteSetAsset, List<ActionConfigAsset>> _users = new();
        private readonly HashSet<ScriptableObject> _edited = new();
        private string[] _folders, _folderLabels;
        private readonly Dictionary<ScriptableObject, string> _paths = new();
        private Vector2 _left, _right;
        private bool _refresh = true, _rebuild;

        [MenuItem("Tools/ActionSystem/路由优先级", priority = 301)]
        private static void ShowWindow() => Open(Selection.activeObject as ScriptableObject);

        internal static void Open(ScriptableObject asset)
        {
            var window = GetWindow<RoutePriorityWindow>("路由优先级");
            window.minSize = new Vector2(940, 380);
            if (asset is ActionConfigAsset || asset is ActionRouteSetAsset)
            {
                window._selected = asset;
                window._folder = Folder(asset);
                window._query = window._assetQuery = "";
                window._overview = false;
                window._onlyMismatch = false;
            }
            window._refresh = true;
            window._left = window._right = Vector2.zero;
            window.Show();
        }

        private static string Folder(ScriptableObject asset) =>
            Path.GetDirectoryName(AssetDatabase.GetAssetPath(asset))?.Replace('\\', '/');

        private void OnEnable() => Undo.undoRedoPerformed += Refresh;
        private void OnDisable() => Undo.undoRedoPerformed -= Refresh;
        private void OnProjectChange() => Refresh();
        private void OnFocus() => Refresh();

        private void Refresh()
        {
            _refresh = true;
            Repaint();
        }

        private void Scan()
        {
            _refresh = false;
            RoutePriorityService.Scan(_assets, _users);
            _paths.Clear();
            foreach (var asset in _assets) _paths[asset] = Folder(asset);
            _folders = new[] { "全部目录" }.Concat(_paths.Values.Distinct().OrderBy(x => x)).ToArray();
            _folderLabels = _folders.Select(f => string.Join(" › ", f.Split('/').Reverse().Take(3).Reverse())).ToArray();
            if (Array.IndexOf(_folders, _folder) < 0) _folder = _folders[0];
            if (!_selected || !_assets.Contains(_selected)) _selected = _assets.FirstOrDefault(InScope);
            _edited.RemoveWhere(a => !a || !EditorUtility.IsDirty(a));
            _rebuild = true;
        }

        private bool InScope(ScriptableObject asset) => asset && (_folder == _folders[0] || _paths[asset] == _folder);

        private void BuildRows()
        {
            _rebuild = false;
            RoutePriorityService.BuildRows(_overview ? _assets.Where(InScope) : _assets,
                _selected, _overview, _byPriority, _rows);
        }

        private void OnGUI()
        {
            if (Event.current.type == EventType.Layout)
            {
                if (_refresh) Scan();
                if (_rebuild) BuildRows();
            }
            if (_folders == null) return;
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                int index = Mathf.Max(0, Array.IndexOf(_folders, _folder));
                int next = EditorGUILayout.Popup(index, _folderLabels, EditorStyles.toolbarPopup, GUILayout.Width(330));
                if (next != index)
                {
                    _folder = _folders[next];
                    _left = _right = Vector2.zero;
                    _selected = _assets.FirstOrDefault(a => a && (next == 0 || Folder(a) == _folder));
                    _rebuild = true;
                }
                if (GUILayout.Button("刷新", EditorStyles.toolbarButton)) Refresh();
                if (GUILayout.Button(_byPriority ? "排序 · 高到低" : "排序 · 收集顺序", EditorStyles.toolbarButton))
                {
                    _byPriority = !_byPriority;
                    _rebuild = true;
                }
                _onlyMismatch = GUILayout.Toggle(_onlyMismatch, "只看缓冲/执行差异", EditorStyles.toolbarButton);
                GUILayout.FlexibleSpace();
                using (new EditorGUI.DisabledScope(_edited.Count == 0 || EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    if (GUILayout.Button($"保存涉及资产 ({_edited.Count})", EditorStyles.toolbarButton))
                    {
                        foreach (var owner in _edited)
                            if (owner) AssetDatabase.SaveAssetIfDirty(owner);
                        Refresh();
                    }
                }
            }
            EditorGUILayout.HelpBox("同批可执行候选中数值大者优先。同分时客户端先看较新请求，再看收集顺序。橙色仅提示缓冲与执行优先级不同。\n修改立即写入来源，可撤销。共享集影响全部引用动作。保存会写入该资产上的其他未保存改动，联机需另行同步整图。", MessageType.Info);
            using (new EditorGUILayout.HorizontalScope())
            {
                using (new EditorGUILayout.VerticalScope(GUILayout.Width(265)))
                {
                    _assetQuery = EditorGUILayout.TextField(_assetQuery, EditorStyles.toolbarSearchField);
                    if (GUILayout.Button("目录总览 · 共享来源去重", EditorStyles.miniButton))
                    {
                        _overview = true;
                        _rebuild = true;
                        _right = Vector2.zero;
                    }
                    _left = EditorGUILayout.BeginScrollView(_left);
                    foreach (var asset in _assets)
                    {
                        if (!InScope(asset) || Label(asset).IndexOf(_assetQuery, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        var label = Label(asset).Replace("_Action_", " · ").Replace("_RouteSet_", " · ");
                        if (GUILayout.Toggle(!_overview && asset == _selected, new GUIContent(label, AssetDatabase.GetAssetPath(asset)),
                            EditorStyles.miniButton, GUILayout.Height(23)) && (_overview || asset != _selected))
                        {
                            _selected = asset;
                            _overview = false;
                            _right = Vector2.zero;
                            _rebuild = true;
                        }
                    }
                    EditorGUILayout.EndScrollView();
                }
                using (new EditorGUILayout.VerticalScope())
                {
                    if (!_selected) return;
                    EditorGUILayout.LabelField(_overview ? "目录总览 · 按来源比较缓冲与执行" : Label(_selected), EditorStyles.boldLabel);
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        GUILayout.Label("筛选目标 / 输入 / 窗口 / 来源", GUILayout.Width(185));
                        _query = EditorGUILayout.TextField(_query, EditorStyles.toolbarSearchField);
                    }
                    if (!_overview && _selected is ActionRouteSetAsset set) Usage(set);
                    _right = EditorGUILayout.BeginScrollView(_right);
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                    {
                        Cell("优先级", 64); Cell("裁决", 48); Cell("窗口", 108);
                        Cell("输入 / 触发", 180); Cell("执行目标", 306); Cell("来源 / 序号（点击定位）", 310);
                    }
                    int count = 0;
                    foreach (var row in _rows)
                    {
                        if (!row.Owner || (_onlyMismatch && !row.Mismatch) ||
                            row.Search.IndexOf(_query, StringComparison.OrdinalIgnoreCase) < 0) continue;
                        DrawRow(row, count++);
                    }
                    if (count == 0) EditorGUILayout.LabelField("没有匹配的路由");
                    EditorGUILayout.EndScrollView();
                }
            }
        }

        private static void Cell(string text, int width) =>
            GUILayout.Label(new GUIContent(text, text), GUILayout.Width(width));

        private void Usage(ActionRouteSetAsset set)
        {
            var names = _users.TryGetValue(set, out var list) ? string.Join("\n", list.Select(Label)) : "暂无引用";
            GUILayout.Label(new GUIContent($"共享集 · {list?.Count ?? 0} 个动作引用（悬停查看）", names));
        }

        private void DrawRow(Row row, int index)
        {
            using (new EditorGUILayout.HorizontalScope(index % 2 == 0 ? EditorStyles.helpBox : GUIStyle.none))
            {
                var old = GUI.backgroundColor;
                if (row.Mismatch) GUI.backgroundColor = new Color(1f, .55f, .14f);
                using (new EditorGUI.DisabledScope(EditorApplication.isPlayingOrWillChangePlaymode))
                {
                    int priority = EditorGUILayout.DelayedIntField(row.Route.Priority, GUILayout.Width(64));
                    if (priority != row.Route.Priority) Change(row, priority);
                }
                GUI.backgroundColor = old;
                Cell(row.Route.ArbitrationTiming == RouteArbitrationTiming.Immediate ? "即时" : "帧末", 48);
                Cell(row.Window, 108);
                Cell(row.Input, 180);
                Cell(row.Target, 306);
                string usage = row.Owner is ActionRouteSetAsset set && _users.TryGetValue(set, out var users)
                    ? $"[{users.Count} 动作] " : "";
                if (GUILayout.Button(new GUIContent(usage + row.Source, AssetDatabase.GetAssetPath(row.Owner)),
                    EditorStyles.miniButton, GUILayout.Width(310)))
                {
                    Selection.activeObject = row.Owner;
                    EditorGUIUtility.PingObject(row.Owner);
                }
            }
        }

        private void Change(Row row, int priority)
        {
            var routes = Routes(row.Owner);
            if (routes == null || row.Index >= routes.Count || routes[row.Index] != row.Route)
            {
                ShowNotification(new GUIContent("来源已变动，请刷新后重试"));
                Refresh();
                return;
            }
            RoutePriorityService.SetPriority(row, priority);
            _edited.Add(row.Owner);
            _rebuild = true;
            Repaint();
        }
    }
}
