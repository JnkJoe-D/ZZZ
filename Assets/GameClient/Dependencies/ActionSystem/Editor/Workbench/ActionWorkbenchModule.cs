// 现代化升级：彻底业务解耦与数据源解耦，还原丰富生产力（概览看板、映射诊断、动作资产面板与可选列控制）。
// 绝不硬编码任何削韧/韧性等业务列，支持 JSON、SO 等任意提供 Id 和 Name 的通用数据源。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using ActionSystem.Editor.Workbench;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    [Flags]
    public enum ActionWorkbenchColumn
    {
        None = 0,
        Id = 1 << 0,
        Name = 1 << 1,
        MatchStatus = 1 << 2,
        TargetAsset = 1 << 3,
        Operations = 1 << 4,
        Default = Id | Name | MatchStatus | TargetAsset | Operations,
        All = Id | Name | MatchStatus | TargetAsset | Operations
    }

    [InitializeOnLoad]
    public sealed class ActionWorkbenchModule : WorkbenchModule
    {
        private const string ColumnPrefKey = "ActionSystem_Workbench_VisibleCols_";

        private IReadOnlyList<ActionConfigAsset> _actions = Array.Empty<ActionConfigAsset>();
        private List<IActionContentSource> _sources = new();
        private List<ActionSourceItem> _currentSourceItems = new();
        private List<ActionContentMapping> _mappings = new();
        private string _selectedSourceId;
        private string _error;

        // 视图状态缓存
        private string _mappingSearch = string.Empty;
        private int _mappingFilterMode = 0; // 0: 全部, 1: 完全匹配, 2: 需同步ID, 3: 无匹配资产
        private Vector2 _overviewScroll;
        private Vector2 _mappingScroll;
        private Vector2 _actionScroll;

        private string _actionSearch = string.Empty;
        private int _actionFilterMode = 0; // 0: 全部, 1: 时间轴正常, 2: 时间轴缺失

        private ActionWorkbenchColumn _visibleColumns = ActionWorkbenchColumn.Default;

        static ActionWorkbenchModule() => WorkbenchModules.Register("action-system", () => new ActionWorkbenchModule());

        public override void Register(WorkbenchRegistration registration)
        {
            registration.AddPage(new WorkbenchPage("actions.overview", "概览看板", 5, DrawOverview));
            registration.AddPage(new WorkbenchPage("actions.mapping", "动作映射", 10, DrawMappings));
            registration.AddPage(new WorkbenchPage("actions.assets", "动作资产", 20, DrawActions));
        }

        public override void Refresh(WorkbenchContext context)
        {
            _actions = Array.Empty<ActionConfigAsset>();
            _mappings.Clear();
            _currentSourceItems.Clear();
            _sources.Clear();
            _error = null;

            if (context.Workspace == null) return;

            // 加载列可见性偏好
            int savedCols = EditorPrefs.GetInt(ColumnPrefKey + context.Workspace.Id, (int)ActionWorkbenchColumn.Default);
            _visibleColumns = (ActionWorkbenchColumn)savedCols;

            // 1. 获取工作区资产
            _actions = ActionEditorSources.WorkspaceSource.GetActions(context.Workspace.Id);

            // 2. 获取数据源（基于生效配置解析）
            var effective = ActionWorkbenchSettings.instance.ResolveEffective(context.Workspace);
            if (effective?.Sources != null)
            {
                _sources.AddRange(effective.Sources.Where(source => source != null));
            }
            _sources.AddRange(ActionContentSources.All);

            // 过滤重复数据源 ID
            var distinctSources = new List<IActionContentSource>();
            var seenIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (var s in _sources)
            {
                if (s != null && seenIds.Add(s.Id)) distinctSources.Add(s);
            }
            _sources = distinctSources;

            var selectedSource = _sources.FirstOrDefault(item => item.Id == _selectedSourceId) ?? _sources.FirstOrDefault();
            if (selectedSource != null)
            {
                _selectedSourceId = selectedSource.Id;
                try
                {
                    _currentSourceItems = (selectedSource.GetItems(context.Workspace) ?? Array.Empty<ActionSourceItem>()).ToList();
                    string template = effective?.NamingTemplate ?? ActionWorkbenchSettings.DefaultNamingTemplate;
                    _mappings = ActionContentMapper.Build(_currentSourceItems, _actions, context.Workspace, template);
                }
                catch (Exception exception)
                {
                    _error = exception.Message;
                }
            }
        }

        // ═══════════════════════════════════════════════════════════════════
        //  1. 概览看板视图 (Overview)
        // ═══════════════════════════════════════════════════════════════════

        // ═══════════════════════════════════════════════════════════════════
        //  1. 概览看板视图 (Overview - 现代化仪表盘全新重构，物理级杜绝横向滚动条)
        // ═══════════════════════════════════════════════════════════════════

        private void DrawOverview(WorkbenchContext context)
        {
            if (context.Workspace == null)
            {
                EditorGUILayout.HelpBox("请先在顶部选择一个工作区。", MessageType.Info);
                return;
            }

            int total = _mappings.Count;
            int exactMatch = _mappings.Count(m => m.State == ActionMappingState.Exact);
            int fuzzyMatch = _mappings.Count(m => m.State == ActionMappingState.FuzzyNameExactId);
            int needSyncId = _mappings.Count(m => m.CanSyncId);
            int missing = _mappings.Count(m => m.State == ActionMappingState.Missing);
            float ratio = total > 0 ? (float)(exactMatch + fuzzyMatch) / total : 1f;

            var settings = ActionWorkbenchSettings.instance.Get(context.Workspace);

            _overviewScroll = EditorGUILayout.BeginScrollView(_overviewScroll, false, false);
            {
                EditorGUILayout.Space(6f);

                // ─────────────────────────────────────────────────────────
                // 板块 1：工作区对齐概况与健康度总览
                // ─────────────────────────────────────────────────────────
                WorkbenchUIStyles.BeginCard("工作区动作资产健康度");
                {
                    // 1.1 覆盖度进度概况
                    using (new EditorGUILayout.HorizontalScope())
                    {
                        EditorGUILayout.LabelField("动作对齐覆盖度", EditorStyles.boldLabel, GUILayout.Width(110f));
                        EditorGUILayout.LabelField($"{(ratio * 100f):0.0}% ({exactMatch + fuzzyMatch}/{total})", EditorStyles.boldLabel, GUILayout.Width(130f));

                        GUILayout.FlexibleSpace();

                        if (total == 0)
                        {
                            DrawOverviewBadge("暂无数据源条目", new Color(0.5f, 0.5f, 0.5f, 0.25f), Color.gray);
                        }
                        else if (missing == 0 && needSyncId == 0)
                        {
                            DrawOverviewBadge("全部动作资产就绪", new Color(0.2f, 0.72f, 0.35f, 0.25f), new Color(0.2f, 0.72f, 0.35f, 1f));
                        }
                        else
                        {
                            string alert = missing > 0 ? $"待创建资产 {missing} 项" : $"需同步 ID {needSyncId} 项";
                            DrawOverviewBadge(alert, new Color(0.95f, 0.6f, 0.2f, 0.25f), new Color(0.95f, 0.6f, 0.2f, 1f));
                        }
                    }

                    EditorGUILayout.Space(3f);

                    // 1.2 覆盖度进度条（自适应铺满）
                    Rect barRect = EditorGUILayout.GetControlRect(false, 14f, GUILayout.ExpandWidth(true));
                    EditorGUI.DrawRect(barRect, new Color(0.14f, 0.14f, 0.16f, 1f));
                    EditorGUI.DrawRect(new Rect(barRect.x, barRect.y, barRect.width * ratio, barRect.height),
                        ratio > 0.8f ? new Color(0.22f, 0.75f, 0.42f, 1f) : new Color(0.95f, 0.62f, 0.22f, 1f));

                    EditorGUILayout.Space(8f);

                    // 1.3 诊断指标明细清单（弹性纵向行，左侧说明、右侧数值，自适应宽度，物理级避免横向溢出）
                    DrawMetricRow("数据源配置条目总数", $"{total} 项", new Color(0.6f, 0.6f, 0.6f, 1f), "当前选定数据源包含的条目总数");
                    DrawMetricRow("完全匹配动作资产", $"{exactMatch} 项", new Color(0.2f, 0.72f, 0.35f, 1f), "数据源 ID 与资产文件名均完全对齐并就绪");
                    DrawMetricRow("需同步 ID 的动作资产", $"{needSyncId} 项", new Color(0.95f, 0.65f, 0.25f, 1f), "文件名匹配但资产内部 ID 尚未同步写入", needSyncId > 0);
                    DrawMetricRow("尚未创建的动作资产", $"{missing} 项", new Color(0.88f, 0.3f, 0.25f, 1f), "工程中尚未创建对应的 ActionConfigAsset 资产", missing > 0);
                    DrawMetricRow("名称微差异但 ID 对齐", $"{fuzzyMatch} 项", new Color(0.25f, 0.65f, 0.95f, 1f), "数字 ID 完全一致，文件名存在轻微差异");
                }
                WorkbenchUIStyles.EndCard();

                EditorGUILayout.Space(6f);

                // ─────────────────────────────────────────────────────────
                // 板块 2：常用快捷批处理与工作区导航
                // ─────────────────────────────────────────────────────────
                WorkbenchUIStyles.BeginCard("快捷批处理与导航");
                {
                    // 操作行 A: 批量生成
                    DrawActionRow(
                        "一键生成缺失 Action 资产",
                        $"当前有 {missing} 项数据源条目尚未创建动作资产。",
                        $"批量创建缺失资产 ({missing})",
                        missing > 0 && settings != null,
                        () => ExecuteBatchCreate(context, _mappings.Where(m => m.CanCreateAction)),
                        highlight: missing > 0);

                    EditorGUILayout.Space(3f);

                    // 操作行 B: 批量同步 ID
                    DrawActionRow(
                        "一键同步 Action ID",
                        $"当前有 {needSyncId} 项资产的文件名匹配但 ID 不一致。",
                        $"批量同步所有 ID ({needSyncId})",
                        needSyncId > 0,
                        () =>
                        {
                            int count = ActionContentMapper.BatchSyncAllIds(_mappings);
                            EditorUtility.DisplayDialog("提示", $"成功同步了 {count} 项 Action ID！", "确定");
                            context.Refresh();
                        },
                        highlight: needSyncId > 0);

                    EditorGUILayout.Space(3f);

                    // 操作行 C: 目录浏览
                    string dir = settings?.ActionDirectory ?? "未配置";
                    DrawActionRow(
                        "在 Project 窗口中定位动作目录",
                        $"当前工作区包含 {_actions.Count} 个动作资产 | 目录：{dir}",
                        "在 Project 中定位",
                        settings != null && !string.IsNullOrEmpty(settings.ActionDirectory),
                        () =>
                        {
                            if (settings != null && !string.IsNullOrEmpty(settings.ActionDirectory))
                            {
                                var folder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(settings.ActionDirectory);
                                if (folder != null)
                                {
                                    Selection.activeObject = folder;
                                    EditorGUIUtility.PingObject(folder);
                                }
                            }
                        });
                }
                WorkbenchUIStyles.EndCard();

                EditorGUILayout.Space(8f);
            }
            EditorGUILayout.EndScrollView();
        }

        private static void DrawOverviewBadge(string text, Color bg, Color textCol)
        {
            var content = new GUIContent(text);
            var size = EditorStyles.miniBoldLabel.CalcSize(content);
            float w = size.x + 16f;
            var rect = GUILayoutUtility.GetRect(w, 18f, GUILayout.Width(w), GUILayout.Height(18f));
            EditorGUI.DrawRect(rect, bg);
            GUI.Label(rect, text, new GUIStyle(EditorStyles.miniBoldLabel)
            {
                alignment = TextAnchor.MiddleCenter,
                normal = { textColor = textCol }
            });
        }

        private static void DrawMetricRow(string title, string countText, Color accentColor, string tip, bool isWarning = false)
        {
            Rect rowRect = EditorGUILayout.BeginHorizontal(EditorStyles.helpBox, GUILayout.Height(26f), GUILayout.ExpandWidth(true));
            {
                // 左侧彩色指示条
                Rect barRect = new Rect(rowRect.x, rowRect.y, 3.5f, rowRect.height);
                EditorGUI.DrawRect(barRect, accentColor);
                GUILayout.Space(6f);

                // 标题
                GUILayout.Label(new GUIContent(title, tip), EditorStyles.boldLabel, GUILayout.Width(170f));

                // 说明提示（自适应占满中间区域）
                GUILayout.Label(new GUIContent(tip), EditorStyles.wordWrappedMiniLabel);

                GUILayout.FlexibleSpace();

                // 数值
                GUIStyle countStyle = new GUIStyle(EditorStyles.boldLabel)
                {
                    alignment = TextAnchor.MiddleRight,
                    normal = { textColor = isWarning ? accentColor : new Color(0.9f, 0.9f, 0.9f, 1f) }
                };
                GUILayout.Label(countText, countStyle, GUILayout.Width(65f));
            }
            EditorGUILayout.EndHorizontal();
        }

        private static void DrawActionRow(string title, string desc, string buttonText, bool enabled, Action action, bool highlight = false)
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.helpBox, GUILayout.Height(36f), GUILayout.ExpandWidth(true));
            {
                GUILayout.Space(4f);
                using (new EditorGUILayout.VerticalScope())
                {
                    EditorGUILayout.LabelField(title, EditorStyles.boldLabel, GUILayout.Height(16f));
                    EditorGUILayout.LabelField(desc, EditorStyles.wordWrappedMiniLabel);
                }

                GUILayout.FlexibleSpace();

                using (new EditorGUI.DisabledScope(!enabled))
                {
                    Color prevBg = GUI.backgroundColor;
                    if (highlight && enabled) GUI.backgroundColor = new Color(0.3f, 0.8f, 0.45f, 1f);
                    if (GUILayout.Button(buttonText, GUILayout.Width(170f), GUILayout.Height(26f)))
                    {
                        action?.Invoke();
                    }
                    GUI.backgroundColor = prevBg;
                }
            }
            EditorGUILayout.EndHorizontal();
        }

        // ═══════════════════════════════════════════════════════════════════
        //  2. 动作映射面板视图 (ActionMapping)
        // ═══════════════════════════════════════════════════════════════════

        private void DrawMappings(WorkbenchContext context)
        {
            if (context.Workspace == null)
            {
                EditorGUILayout.HelpBox("请先在顶部选择一个工作区。", MessageType.Info);
                return;
            }

            // 1. 顶部工具栏（尺寸紧凑优化，物理级杜绝右侧按钮溢出与截断）
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar, GUILayout.Height(26f)))
            {
                GUILayout.Label("数据源:", GUILayout.Width(45f));
                int selectedIndex = _sources.FindIndex(s => s.Id == _selectedSourceId);
                if (selectedIndex < 0) selectedIndex = 0;
                string[] sourceNames = _sources.Select(s => s.DisplayName).ToArray();
                if (sourceNames.Length == 0) sourceNames = new[] { "无可用数据源" };

                int nextIndex = EditorGUILayout.Popup(selectedIndex, sourceNames, EditorStyles.toolbarPopup, GUILayout.Width(130f));
                if (nextIndex != selectedIndex && nextIndex < _sources.Count)
                {
                    _selectedSourceId = _sources[nextIndex].Id;
                    context.Refresh();
                }

                EditorGUILayout.Space(4f);
                GUILayout.Label("搜索:", GUILayout.Width(32f));
                _mappingSearch = EditorGUILayout.TextField(_mappingSearch, EditorStyles.toolbarSearchField, GUILayout.Width(110f));
                if (GUILayout.Button("✕", EditorStyles.toolbarButton, GUILayout.Width(18f)))
                {
                    _mappingSearch = string.Empty;
                    GUI.FocusControl(null);
                }

                EditorGUILayout.Space(4f);
                string[] filterOptions = new[]
                {
                    $"全部 ({_mappings.Count})",
                    $"完全匹配 ({_mappings.Count(m => m.State == ActionMappingState.Exact)})",
                    $"需同步 ID ({_mappings.Count(m => m.CanSyncId)})",
                    $"待创建资产 ({_mappings.Count(m => m.State == ActionMappingState.Missing)})"
                };
                _mappingFilterMode = EditorGUILayout.Popup(_mappingFilterMode, filterOptions, EditorStyles.toolbarPopup, GUILayout.Width(110f));

                EditorGUILayout.Space(4f);
                DrawColumnConfigButton(context);

                GUILayout.FlexibleSpace();

                // 批处理菜单按钮
                if (GUILayout.Button("批处理操作", EditorStyles.toolbarDropDown, GUILayout.Width(82f)))
                {
                    ShowMappingBatchMenu(context);
                }

                int missingCount = _mappings.Count(m => m.CanCreateAction);
                using (new EditorGUI.DisabledScope(missingCount == 0))
                {
                    Color prevBg = GUI.backgroundColor;
                    if (missingCount > 0) GUI.backgroundColor = new Color(0.3f, 0.78f, 0.42f, 1f);
                    if (GUILayout.Button($"批量生成 ({missingCount})", EditorStyles.toolbarButton, GUILayout.Width(85f)))
                    {
                        ExecuteBatchCreate(context, _mappings.Where(m => m.CanCreateAction));
                    }
                    GUI.backgroundColor = prevBg;
                }

                if (GUILayout.Button("重新诊断", EditorStyles.toolbarButton, GUILayout.Width(65f)))
                {
                    context.Refresh();
                }
            }

            if (_error != null) EditorGUILayout.HelpBox(_error, MessageType.Error);

            // 2. 表头（统一死锁 Rect 管线，绝对居中居左）
            DrawMappingTableHeader();

            // 3. 表格内容
            _mappingScroll = EditorGUILayout.BeginScrollView(_mappingScroll, false, false, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            var filtered = FilterMappingRows();

            if (filtered.Count == 0)
            {
                EditorGUILayout.HelpBox("未找到符合条件的映射条目。", MessageType.None);
            }
            else
            {
                for (int i = 0; i < filtered.Count; i++)
                {
                    DrawMappingTableRow(filtered[i], i, context);
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private List<ActionContentMapping> FilterMappingRows()
        {
            return _mappings.Where(row =>
            {
                if (_mappingFilterMode == 1 && row.State != ActionMappingState.Exact) return false;
                if (_mappingFilterMode == 2 && !row.CanSyncId) return false;
                if (_mappingFilterMode == 3 && row.State != ActionMappingState.Missing) return false;

                if (!string.IsNullOrEmpty(_mappingSearch))
                {
                    string q = _mappingSearch.ToLowerInvariant();
                    bool idMatch = row.Source != null && row.Source.Id.ToString().Contains(q);
                    bool nameMatch = row.Source != null && row.Source.Name != null && row.Source.Name.ToLowerInvariant().Contains(q);
                    bool fileMatch = row.ExpectedFileName != null && row.ExpectedFileName.ToLowerInvariant().Contains(q);
                    bool assetMatch = row.Candidates.Any(c => c != null && c.name.ToLowerInvariant().Contains(q));
                    if (!idMatch && !nameMatch && !fileMatch && !assetMatch) return false;
                }
                return true;
            }).ToList();
        }

        private void DrawMappingTableHeader()
        {
            WorkbenchUIStyles.BeginTableHeader();
            {
                WorkbenchUIStyles.DrawHeaderCell("#", 36f, TextAnchor.MiddleCenter);
                if (IsColVisible(ActionWorkbenchColumn.Id))
                    WorkbenchUIStyles.DrawHeaderCell("ID", 80f, TextAnchor.MiddleCenter);
                if (IsColVisible(ActionWorkbenchColumn.Name))
                    WorkbenchUIStyles.DrawHeaderCell("Name", 180f, TextAnchor.MiddleCenter);
                if (IsColVisible(ActionWorkbenchColumn.MatchStatus))
                    WorkbenchUIStyles.DrawHeaderCell("匹配结果", 120f, TextAnchor.MiddleCenter);
                if (IsColVisible(ActionWorkbenchColumn.TargetAsset))
                    WorkbenchUIStyles.DrawHeaderCell("目标资产", 240f, TextAnchor.MiddleCenter);

                GUILayout.FlexibleSpace();

                if (IsColVisible(ActionWorkbenchColumn.Operations))
                    WorkbenchUIStyles.DrawHeaderCell("操作", 70f, TextAnchor.MiddleCenter);
            }
            WorkbenchUIStyles.EndTableHeader();
        }

        private void DrawMappingTableRow(ActionContentMapping row, int index, WorkbenchContext context)
        {
            float rowHeight = WorkbenchUIStyles.FixedRowHeight;
            WorkbenchUIStyles.BeginTableRow(index, rowHeight);
            {
                // 1. # 序号：水平居中 + 垂直居中（36px）
                WorkbenchUIStyles.DrawTextCell((index + 1).ToString(), 36f, rowHeight, TextAnchor.MiddleCenter);

                // 2. ID：水平居中 + 垂直居中粗体（80px）
                if (IsColVisible(ActionWorkbenchColumn.Id))
                {
                    WorkbenchUIStyles.DrawTextCell(row.Source?.Id.ToString() ?? "-", 80f, rowHeight, TextAnchor.MiddleCenter, bold: true);
                }

                // 3. Name：水平居中 + 垂直居中（180px）
                if (IsColVisible(ActionWorkbenchColumn.Name))
                {
                    WorkbenchUIStyles.DrawTextCell(row.Source?.Name ?? "-", 180f, rowHeight, TextAnchor.MiddleCenter);
                }

                // 4. 匹配结果：水平居中 + 垂直居中胶囊徽标（120px）
                if (IsColVisible(ActionWorkbenchColumn.MatchStatus))
                {
                    DrawMappingStatusBadge(row.State, 120f, rowHeight);
                }

                // 5. 目标资产：只读 ObjectField 槽位（240px，水平与垂直居中，带图标和名称，支持点击定位）
                if (IsColVisible(ActionWorkbenchColumn.TargetAsset))
                {
                    WorkbenchUIStyles.DrawReadOnlyObjectFieldCell<ActionConfigAsset>(row.MatchedAsset, 240f, rowHeight);
                }

                GUILayout.FlexibleSpace();

                // 6. 操作按钮：单个集成操作按钮（靠最右侧，70px，几何居中）
                if (IsColVisible(ActionWorkbenchColumn.Operations))
                {
                    WorkbenchUIStyles.DrawOperationMenuCell(70f, rowHeight, () =>
                    {
                        var menu = new WorkbenchMenuBuilder();

                        // 1. 同步 ID
                        if (row.MatchedAsset != null && row.Source != null)
                        {
                            bool needSyncId = (row.MatchedAsset.ID != row.Source.Id);
                            string syncIdText = needSyncId 
                                ? $"同步 ID 为 {row.Source.Id}" 
                                : $"同步 ID (已为 {row.Source.Id})";

                            menu.Add(syncIdText, () =>
                            {
                                ActionContentMapper.SyncSingleId(row);
                                context.Refresh();
                            });
                        }
                        else
                        {
                            menu.AddDisabled("同步 ID (未关联资产)");
                        }

                        // 2. 同步名称
                        if (row.MatchedAsset != null && !string.IsNullOrEmpty(row.ExpectedFileName))
                        {
                            string currentAssetName = System.IO.Path.GetFileNameWithoutExtension(UnityEditor.AssetDatabase.GetAssetPath(row.MatchedAsset));
                            bool needSyncName = !string.Equals(currentAssetName, row.ExpectedFileName, StringComparison.OrdinalIgnoreCase);
                            string syncNameText = needSyncName
                                ? $"同步名称为 {row.ExpectedFileName}"
                                : $"同步名称 (当前已匹配)";

                            menu.Add(syncNameText, () =>
                            {
                                string err = ActionContentMapper.SyncSingleName(row);
                                if (!string.IsNullOrEmpty(err))
                                {
                                    EditorUtility.DisplayDialog("提示", $"同步名称失败：{err}", "确定");
                                }
                                context.Refresh();
                            });
                        }
                        else
                        {
                            menu.AddDisabled("同步名称 (未关联资产)");
                        }

                        // 3. 在 Inspector 中编辑
                        if (row.MatchedAsset != null)
                        {
                            menu.Add("在 Inspector 中编辑", () =>
                            {
                                Selection.activeObject = row.MatchedAsset;
                            });
                        }
                        else
                        {
                            menu.AddDisabled("在 Inspector 中编辑 (未关联资产)");
                        }

                        // 备用兜底：未创建时提供生成
                        if (row.MatchedAsset == null && row.Source != null)
                        {
                            menu.AddSeparator();
                            menu.Add("生成 Action 资产", () =>
                            {
                                ExecuteCreateSingle(context, row.Source);
                            });
                        }

                        menu.ShowAsContext();
                    });
                }
            }
            WorkbenchUIStyles.EndTableRow();
        }

        private static void DrawMappingStatusBadge(ActionMappingState state, float colWidth, float rowHeight)
        {
            string label;
            Color col;

            switch (state)
            {
                case ActionMappingState.Exact:
                    label = "完全匹配";
                    col = new Color(0.2f, 0.72f, 0.35f, 0.95f);
                    break;
                case ActionMappingState.FuzzyNameExactId:
                    label = "名称差异/ID一致";
                    col = new Color(0.25f, 0.65f, 0.95f, 0.95f);
                    break;
                case ActionMappingState.IdMismatch:
                    label = "需同步 ID";
                    col = new Color(0.95f, 0.65f, 0.25f, 0.95f);
                    break;
                case ActionMappingState.Missing:
                    label = "待创建资产";
                    col = new Color(0.88f, 0.3f, 0.25f, 0.95f);
                    break;
                case ActionMappingState.Conflict:
                    label = "ID冲突";
                    col = new Color(0.9f, 0.45f, 0.2f, 0.95f);
                    break;
                default:
                    label = state.ToString();
                    col = Color.gray;
                    break;
            }

            Color bg = new Color(col.r, col.g, col.b, 0.22f);
            WorkbenchUIStyles.DrawBadgeCell(label, bg, col, colWidth, rowHeight, 105f, 18f);
        }

        private void ShowMappingBatchMenu(WorkbenchContext context)
        {
            var menu = new GenericMenu();

            // 1. 一键同步所有不匹配的 ID
            int syncIdCount = _mappings.Count(m => m.CanSyncId);
            if (syncIdCount > 0)
            {
                menu.AddItem(new GUIContent($"一键同步所有不匹配的 ID ({syncIdCount})"), false, () =>
                {
                    int done = ActionContentMapper.BatchSyncAllIds(_mappings);
                    EditorUtility.DisplayDialog("提示", $"成功同步了 {done} 项 Action ID！", "确定");
                    context.Refresh();
                });
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("一键同步所有不匹配的 ID (已全部一致)"));
            }

            // 2. 一键同步所有不匹配格式名称（带重复 ID 防护校验）
            bool hasDuplicateIds = ActionContentMapper.HasDuplicateActionIds(_actions, out var duplicateIds);
            if (hasDuplicateIds)
            {
                string idList = string.Join(", ", duplicateIds);
                menu.AddDisabledItem(new GUIContent($"一键同步所有不匹配格式名称 (存在重复 ID [{idList}] 冲突，不可用)"));
            }
            else
            {
                int nameMismatchCount = _mappings.Count(m => m.CanSyncName);
                if (nameMismatchCount > 0)
                {
                    menu.AddItem(new GUIContent($"一键同步所有不匹配格式名称 ({nameMismatchCount})"), false, () =>
                    {
                        int done = ActionContentMapper.BatchSyncAllNames(_mappings, _actions, out string error);
                        if (!string.IsNullOrEmpty(error))
                        {
                            EditorUtility.DisplayDialog("提示", error, "确定");
                        }
                        else
                        {
                            EditorUtility.DisplayDialog("提示", $"成功同步了 {done} 项动作资产名称！", "确定");
                        }
                        context.Refresh();
                    });
                }
                else
                {
                    menu.AddDisabledItem(new GUIContent("一键同步所有不匹配格式名称 (格式已全部对齐)"));
                }
            }

            // 3. 批量生成缺失 Action 资产
            int missingCount = _mappings.Count(m => m.CanCreateAction);
            if (missingCount > 0)
            {
                menu.AddItem(new GUIContent($"为所有缺失项批量生成 Action 资产 ({missingCount})"), false, () =>
                {
                    ExecuteBatchCreate(context, _mappings.Where(m => m.CanCreateAction));
                });
            }
            else
            {
                menu.AddDisabledItem(new GUIContent("为所有缺失项批量生成 Action 资产 (已全部生成)"));
            }

            menu.AddSeparator(string.Empty);
            menu.AddItem(new GUIContent("重新扫描与刷新"), false, () => context.Refresh());
            menu.ShowAsContext();
        }

        // ═══════════════════════════════════════════════════════════════════
        //  3. 动作资产面板视图 (Actions)
        // ═══════════════════════════════════════════════════════════════════

        private void DrawActions(WorkbenchContext context)
        {
            if (context.Workspace == null)
            {
                EditorGUILayout.HelpBox("请先在顶部选择一个工作区。", MessageType.Info);
                return;
            }

            // 工具栏（尺寸紧凑，防溢出）
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar, GUILayout.Height(26f)))
            {
                GUILayout.Label("搜索:", GUILayout.Width(32f));
                _actionSearch = EditorGUILayout.TextField(_actionSearch, EditorStyles.toolbarSearchField, GUILayout.Width(130f));
                if (GUILayout.Button("✕", EditorStyles.toolbarButton, GUILayout.Width(18f)))
                {
                    _actionSearch = string.Empty;
                    GUI.FocusControl(null);
                }

                EditorGUILayout.Space(4f);
                string[] filterOptions = new[]
                {
                    $"全部动作 ({_actions.Count})",
                    $"时间轴正常 ({_actions.Count(a => a != null && a.Timeline != null)})",
                    $"未配置时间轴 ({_actions.Count(a => a != null && a.Timeline == null)})"
                };
                _actionFilterMode = EditorGUILayout.Popup(_actionFilterMode, filterOptions, EditorStyles.toolbarPopup, GUILayout.Width(120f));

                GUILayout.FlexibleSpace();
                if (GUILayout.Button("重新扫描", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                {
                    context.Refresh();
                }
            }

            // 表头
            WorkbenchUIStyles.BeginTableHeader();
            {
                WorkbenchUIStyles.DrawHeaderCell("#", 36f, TextAnchor.MiddleCenter);
                WorkbenchUIStyles.DrawHeaderCell("ID", 80f, TextAnchor.MiddleCenter);
                WorkbenchUIStyles.DrawHeaderCell("Action 资产名", 220f, TextAnchor.MiddleCenter);
                WorkbenchUIStyles.DrawHeaderCell("关联时间轴", 240f, TextAnchor.MiddleCenter);
                WorkbenchUIStyles.DrawHeaderCell("派生路由数", 90f, TextAnchor.MiddleCenter);
                GUILayout.FlexibleSpace();
                WorkbenchUIStyles.DrawHeaderCell("操作", 70f, TextAnchor.MiddleCenter);
            }
            WorkbenchUIStyles.EndTableHeader();

            // 表格内容
            _actionScroll = EditorGUILayout.BeginScrollView(_actionScroll, false, false, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
            var filtered = FilterActionAssets();

            if (filtered.Count == 0)
            {
                EditorGUILayout.HelpBox("当前动作目录下未找到符合条件的 ActionConfigAsset 资产。", MessageType.None);
            }
            else
            {
                float rowHeight = WorkbenchUIStyles.FixedRowHeight;
                for (int i = 0; i < filtered.Count; i++)
                {
                    var action = filtered[i];
                    WorkbenchUIStyles.BeginTableRow(i, rowHeight);
                    {
                        // 1. # 序号：水平居中 + 垂直居中（36px）
                        WorkbenchUIStyles.DrawTextCell((i + 1).ToString(), 36f, rowHeight, TextAnchor.MiddleCenter);

                        // 2. ID：水平居中 + 垂直居中粗体（80px）
                        WorkbenchUIStyles.DrawTextCell(action.ID.ToString(), 80f, rowHeight, TextAnchor.MiddleCenter, bold: true);

                        // 3. Action 资产名：水平居中 + 垂直居中（220px）
                        WorkbenchUIStyles.DrawTextCell(action.name, 220f, rowHeight, TextAnchor.MiddleCenter);

                        // 4. 关联时间轴：水平居中 + 垂直居中（240px）
                        if (action.Timeline != null)
                        {
                            WorkbenchUIStyles.DrawReadOnlyObjectFieldCell<ATEditor.ActionTimeline>(action.Timeline, 240f, rowHeight);
                        }
                        else
                        {
                            WorkbenchUIStyles.DrawBadgeCell(
                                "未配置时间轴",
                                new Color(0.85f, 0.3f, 0.25f, 0.25f),
                                null,
                                240f,
                                rowHeight,
                                120f,
                                18f);
                        }

                        // 5. 派生路由数：水平居中 + 垂直居中（90px）
                        int routeCount = action.Routes != null ? action.Routes.Count : 0;
                        WorkbenchUIStyles.DrawTextCell($"{routeCount} 条", 90f, rowHeight, TextAnchor.MiddleCenter);

                        GUILayout.FlexibleSpace();

                        // 6. 操作按钮：单个集成操作按钮（70px，靠最右侧，几何居中）
                        WorkbenchUIStyles.DrawOperationMenuCell(70f, rowHeight, () =>
                        {
                        var menu = new WorkbenchMenuBuilder();
                        menu.Add("在 Inspector 中编辑", () =>
                        {
                            Selection.activeObject = action;
                        });
                        menu.Add("在 Project 中定位资产", () =>
                        {
                            Selection.activeObject = action;
                            EditorGUIUtility.PingObject(action);
                        });
                        menu.Add("打开过渡工作台", () =>
                        {
                            ActionEditorSources.OpenTransitionWorkbench?.Invoke(action);
                        });
                        menu.AddSeparator();
                        menu.Add("删除动作资产...", () =>
                        {
                            if (EditorUtility.DisplayDialog("删除确认", $"确定要将资产 [{action.name}] 移至回收站吗？", "确定", "取消"))
                            {
                                AssetDatabase.MoveAssetToTrash(AssetDatabase.GetAssetPath(action));
                                context.Refresh();
                            }
                        });
                        menu.ShowAsContext();
                    });
                }
                WorkbenchUIStyles.EndTableRow();
                }
            }

            EditorGUILayout.EndScrollView();
        }

        private List<ActionConfigAsset> FilterActionAssets()
        {
            return _actions.Where(a =>
            {
                if (a == null) return false;
                if (_actionFilterMode == 1 && a.Timeline == null) return false;
                if (_actionFilterMode == 2 && a.Timeline != null) return false;

                if (!string.IsNullOrEmpty(_actionSearch))
                {
                    string q = _actionSearch.ToLowerInvariant();
                    bool idMatch = a.ID.ToString().Contains(q);
                    bool nameMatch = a.name.ToLowerInvariant().Contains(q);
                    if (!idMatch && !nameMatch) return false;
                }
                return true;
            }).ToList();
        }

        // ═══════════════════════════════════════════════════════════════════
        //  4. 可选列控制与偏好持久化 (Column Visibility)
        // ═══════════════════════════════════════════════════════════════════

        private bool IsColVisible(ActionWorkbenchColumn col) => (_visibleColumns & col) != 0;

        private void DrawColumnConfigButton(WorkbenchContext context)
        {
            if (GUILayout.Button("列配置", EditorStyles.toolbarDropDown, GUILayout.Width(66f)))
            {
                var menu = new GenericMenu();
                AddColMenuItem(menu, "数据源 ID", ActionWorkbenchColumn.Id, context);
                AddColMenuItem(menu, "数据源条目名", ActionWorkbenchColumn.Name, context);
                AddColMenuItem(menu, "匹配结果", ActionWorkbenchColumn.MatchStatus, context);
                AddColMenuItem(menu, "目标 Action 资产", ActionWorkbenchColumn.TargetAsset, context);
                AddColMenuItem(menu, "操作按钮", ActionWorkbenchColumn.Operations, context);
                menu.AddSeparator(string.Empty);
                menu.AddItem(new GUIContent("全部显示"), false, () =>
                {
                    _visibleColumns = ActionWorkbenchColumn.All;
                    SaveColPrefs(context);
                });
                menu.AddItem(new GUIContent("恢复默认"), false, () =>
                {
                    _visibleColumns = ActionWorkbenchColumn.Default;
                    SaveColPrefs(context);
                });
                menu.ShowAsContext();
            }
        }

        private void AddColMenuItem(GenericMenu menu, string name, ActionWorkbenchColumn col, WorkbenchContext context)
        {
            bool isChecked = IsColVisible(col);
            menu.AddItem(new GUIContent(name), isChecked, () =>
            {
                if (isChecked) _visibleColumns &= ~col;
                else _visibleColumns |= col;
                SaveColPrefs(context);
            });
        }

        private void SaveColPrefs(WorkbenchContext context)
        {
            if (context?.Workspace != null)
            {
                EditorPrefs.SetInt(ColumnPrefKey + context.Workspace.Id, (int)_visibleColumns);
            }
        }

        // ═══════════════════════════════════════════════════════════════════
        //  5. 批处理辅助 (Batch & Single Creation)
        // ═══════════════════════════════════════════════════════════════════

        private static void ExecuteCreateSingle(WorkbenchContext context, ActionSourceItem source)
        {
            if (source == null || context?.Workspace == null) return;
            var effective = ActionWorkbenchSettings.instance.ResolveEffective(context.Workspace);
            if (string.IsNullOrEmpty(effective.ActionDirectory))
            {
                EditorUtility.DisplayDialog("提示", "未能解析到有效动作资产保存目录，请在工作区设置中配置！", "确定");
                return;
            }

            var asset = ActionContentMapper.CreateSingleAction(context.Workspace, source, effective.ActionDirectory, effective.NamingTemplate);
            if (asset != null)
            {
                context.Refresh();
                Selection.activeObject = asset;
                EditorGUIUtility.PingObject(asset);
            }
        }

        private static void ExecuteBatchCreate(WorkbenchContext context, IEnumerable<ActionContentMapping> items)
        {
            if (context?.Workspace == null) return;
            var effective = ActionWorkbenchSettings.instance.ResolveEffective(context.Workspace);
            if (string.IsNullOrEmpty(effective.ActionDirectory))
            {
                EditorUtility.DisplayDialog("提示", "未能解析到有效动作资产保存目录，请在工作区设置中配置！", "确定");
                return;
            }

            var list = items.ToList();
            if (list.Count == 0)
            {
                EditorUtility.DisplayDialog("提示", "当前没有需要创建的动作资产条目。", "确定");
                return;
            }

            if (EditorUtility.DisplayDialog("确认批量生成",
                $"将基于生效配置推导并在目录 '{effective.ActionDirectory}' 下创建/同步 {list.Count} 项 ActionConfigAsset 资产。\n是否继续？",
                "确认创建", "取消"))
            {
                int count = ActionContentMapper.BatchCreateActions(context.Workspace, list, effective.ActionDirectory, effective.NamingTemplate);
                context.Refresh();
                EditorUtility.DisplayDialog("生成完成", $"成功处理了 {count} 个 Action 资产！", "确定");
            }
        }
    }
}

