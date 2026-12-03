// 提炼来源：Assets/Editor/Workbench/UI/WorkbenchMainWindow.cs。
// 保留顶部上下文、页签、内容区与状态栏；业务上下文及具体页面改由模块注册。
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor.Workbench
{
    public class WorkbenchWindow : EditorWindow
    {
        private const string LastWorkspacePrefKey = "ActionSystem_Workbench_LastSelectedWorkspaceId";
        private readonly List<WorkbenchModule> _modules = new();
        private WorkbenchRegistration _registration;
        private WorkspaceCatalog _catalog;
        private WorkbenchContext _context;
        private WorkspaceSettingsPage _settings;
        private string _category = string.Empty;
        private string _workspaceId;
        private string _pageId = "workspace.settings";
        private string _loadError;
        private bool _refreshPending;
        private string[] _pageTitles;
        private WorkbenchPage _openedPage;

        [MenuItem("Window/ActionSystem/配置与资产工作台", priority = 2000)]
        [MenuItem("Tools/ActionSystem/配置与资产工作台", priority = 2000)]
        public static void OpenWindow() => Open();
        public static void Open(string workspaceId = null, string pageId = null)
        {
            var window = GetWindow<WorkbenchWindow>("ActionSystem 工作台");
            window.minSize = new Vector2(880f, 520f);
            if (workspaceId != null) { window._category = string.Empty; window._workspaceId = workspaceId; }
            if (pageId != null) window._pageId = pageId;
            window.QueueRefresh();
            window.Show();
        }

        protected virtual void OnEnable()
        {
            _registration = new WorkbenchRegistration();
            _settings = new WorkspaceSettingsPage();
            foreach (var module in WorkbenchModules.CreateModules())
            {
                _modules.Add(module);
                module.Register(_registration);
            }
            _registration.AddPage(new WorkbenchPage("workspace.settings", "工作区配置", 1000,
                context => _settings.Draw(_catalog, context, _registration.Settings), false));
            _registration.Pages.Sort((a, b) => a.Order != b.Order ? a.Order.CompareTo(b.Order) :
                string.Compare(a.Id, b.Id, StringComparison.Ordinal));
            _pageTitles = _registration.Pages.Select(page => page.Title).ToArray();
            WorkspaceStore.Changed += QueueRefresh;
            EditorApplication.projectChanged += QueueRefresh;
            _workspaceId = EditorPrefs.GetString(LastWorkspacePrefKey, string.Empty);
            QueueRefresh();
        }

        protected virtual void OnDisable()
        {
            _refreshPending = false;
            _openedPage?.Closed?.Invoke();
            _openedPage = null;
            WorkspaceStore.Changed -= QueueRefresh;
            EditorApplication.projectChanged -= QueueRefresh;
            EditorApplication.delayCall -= RefreshNow;
            foreach (var module in _modules) module.Dispose();
            _modules.Clear();
        }

        protected virtual void OnFocus() => QueueRefresh();
        public void QueueRefresh()
        {
            if (_refreshPending) return;
            _refreshPending = true;
            EditorApplication.delayCall += RefreshNow;
        }
        private void RefreshNow()
        {
            _refreshPending = false;
            if (this == null || _registration == null) return;
            try
            {
                _catalog = WorkspaceStore.Load();
                var filtered = FilterWorkspaces();
                var selected = filtered.FirstOrDefault(w => string.Equals(w.Id, _workspaceId, StringComparison.OrdinalIgnoreCase))
                    ?? filtered.FirstOrDefault();
                _workspaceId = selected?.Id;
                _context = new WorkbenchContext(selected, QueueRefresh, Repaint);
                if (selected != null) EditorPrefs.SetString(LastWorkspacePrefKey, selected.Id);
                foreach (var module in _modules) module.Refresh(_context);
                if (_openedPage != null)
                {
                    _openedPage.Closed?.Invoke();
                    _openedPage = null;
                }
                _loadError = null;
            }
            catch (Exception exception) { _loadError = exception.Message; Debug.LogException(exception); }
            Repaint();
        }

        private List<WorkspaceDefinition> FilterWorkspaces() => _catalog.Workspaces.Where(w => w != null &&
            (string.IsNullOrEmpty(_category) || string.Equals(w.Category, _category, StringComparison.OrdinalIgnoreCase)))
            .OrderBy(w => w.Order).ThenBy(w => w.DisplayName).ToList();

        protected virtual void OnGUI()
        {
            if (_registration == null) return;
            if (_catalog == null)
            {
                EditorGUILayout.HelpBox(_loadError ?? "正在加载工作区……", MessageType.Info);
                if (GUILayout.Button("重新加载")) QueueRefresh();
                return;
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar, GUILayout.Height(28f)))
            {
                var categories = new[] { "全部分类" }.Concat(_catalog.Categories).ToArray();
                int categoryIndex = string.IsNullOrEmpty(_category) ? 0 : Array.IndexOf(categories, _category);
                int nextCategory = EditorGUILayout.Popup(Math.Max(0, categoryIndex), categories, EditorStyles.toolbarPopup, GUILayout.Width(110f));
                if (nextCategory != categoryIndex)
                {
                    _category = nextCategory == 0 ? string.Empty : categories[nextCategory];
                    QueueRefresh();
                }
                var workspaces = FilterWorkspaces();
                int selectedIndex = workspaces.FindIndex(w => w.Id == _workspaceId);
                int nextIndex = EditorGUILayout.Popup(selectedIndex,
                    workspaces.Select(w => $"[{w.Category}] {w.DisplayName}").ToArray(),
                    EditorStyles.toolbarPopup, GUILayout.Width(230f));
                if (nextIndex != selectedIndex && nextIndex >= 0)
                {
                    _workspaceId = workspaces[nextIndex].Id;
                    QueueRefresh();
                }
                foreach (var module in _modules) module.DrawToolbar(_context);
                GUILayout.FlexibleSpace();
                if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(65f))) QueueRefresh();
            }
            int active = _registration.Pages.FindIndex(page => page.Id == _pageId);
            if (active < 0) active = 0;
            active = GUILayout.Toolbar(active, _pageTitles, EditorStyles.toolbarButton, GUILayout.Height(26f));
            _pageId = _registration.Pages[active].Id;
            if (_loadError != null) EditorGUILayout.HelpBox(_loadError, MessageType.Error);
            else if (_context != null)
            {
                var page = _registration.Pages[active];
                if (page.RequiresWorkspace && _context.Workspace == null)
                {
                    _openedPage?.Closed?.Invoke();
                    _openedPage = null;
                    EditorGUILayout.HelpBox("请选择工作区，或在工作区配置中创建。", MessageType.Info);
                }
                else
                {
                    if (_openedPage != page)
                    {
                        _openedPage?.Closed?.Invoke();
                        _openedPage = page;
                        page.Opened?.Invoke(_context);
                    }
                    page.Draw(_context);
                }
            }
            GUILayout.FlexibleSpace();
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar, GUILayout.Height(22f)))
            {
                GUILayout.Label(_context?.Workspace?.DisplayName ?? "未选定工作区", EditorStyles.miniLabel);
                foreach (var module in _modules) module.DrawStatus(_context);
            }
        }
    }
}
