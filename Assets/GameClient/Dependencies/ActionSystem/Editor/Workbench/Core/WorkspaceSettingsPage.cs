// 升级重构：完整复刻旧工作台优秀的三级子页面体系（工作区全局配置、角色差异化覆盖、角色工作区管理）。
// 彻底移除顶部单薄的新增分类输入框，将分类列表收敛入“工作区全局配置”；全面支持数据源解耦与实时生效解析预览。
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor.Workbench
{
    internal sealed class WorkspaceSettingsPage
    {
        internal static Action<string> DrawTimelineWorkspace;
        private static int _subTab = 0; // 0: 工作区全局配置, 1: 角色差异化覆盖, 2: 角色工作区管理
        private WorkspaceCatalog _catalog;
        private Vector2 _scroll;

        // 子页面 0：全局配置草稿与数据源输入
        private ActionGlobalWorkbenchConfig _globalDraft;
        private ActionContentSourceAsset _newGlobalSourceInput;

        // 子页面 1：差异化覆盖草稿
        private string _loadedWsId;
        private ActionWorkspaceSettings _wsDraft;

        // 子页面 2：新建工作区表单状态
        private bool _showCreateForm;
        private int _newWsCatIndex;
        private int _newWsSourceIndex;
        private string _newWsId = "Role_NewCharacter";
        private string _newWsDisplayName = "新角色";
        private string _newWsFolderName = "Role/NewCharacter";
        private int _newOrder;
        private string _newDescription = string.Empty;

        // 编辑已有工作区状态
        private string _editingWsId;
        private int _editingWsCatIndex;
        private string _editingWsDisplayName = string.Empty;
        private string _editingWsFolderName = string.Empty;
        private WorkspaceDefinition _editingWorkspaceBaseline;
        private int _editingOrder;
        private string _editingDescription = string.Empty;

        // 分类新增与重命名输入状态
        private bool _showAddCategoryPanel;
        private string _newCategoryInput = string.Empty;
        private string _renamingCategory;
        private string _renameCategoryInput = string.Empty;

        private string[] CategoryOptions => _catalog.Categories.ToArray();

        public void Draw(WorkspaceCatalog catalog, WorkbenchContext context, IReadOnlyList<WorkbenchSettingsSection> sections)
        {
            _catalog = catalog;

            // 1. 顶部二级子导航（Toolbar Tabs，纯中文，高度 26f）
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar, GUILayout.Height(26f));
            {
                string[] subTabs = new[] { "工作区全局配置", "角色差异化覆盖", "角色工作区管理" };
                _subTab = GUILayout.Toolbar(_subTab, subTabs, EditorStyles.toolbarButton, GUILayout.Width(360f));
                GUILayout.FlexibleSpace();
            }
            EditorGUILayout.EndHorizontal();

            EditorGUILayout.Space(6f);

            _scroll = EditorGUILayout.BeginScrollView(_scroll);
            {
                if (_subTab == 0)
                {
                    DrawGlobalSettingsPanel(context);
                }
                else if (_subTab == 1)
                {
                    DrawCharacterOverridePanel(context);
                }
                else
                {
                    DrawWorkspaceManagementPanel(context, sections);
                }
            }
            EditorGUILayout.EndScrollView();
        }

        // ═══════════════════════════════════════════════════════════════════
        //  子页面 0：工作区全局配置 (Global Settings)
        // ═══════════════════════════════════════════════════════════════════

        private void DrawGlobalSettingsPanel(WorkbenchContext context)
        {
            var settings = ActionWorkbenchSettings.instance;
            if (_globalDraft == null)
            {
                _globalDraft = settings.Global.Clone();
            }

            // 卡片 1：工作区全局共享配置
            WorkbenchUIStyles.BeginCard("工作区全局共享配置");
            {
                float oldLabelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 140f;

                // 1. 动作资产根目录
                using (new EditorGUILayout.HorizontalScope())
                {
                    var labelContent = new GUIContent("动作资产根目录", "所有角色动作资产 (ActionConfigAsset) 存放的公共根目录");
                    _globalDraft.ActionConfigRoot = EditorGUILayout.TextField(labelContent, _globalDraft.ActionConfigRoot);
                    if (GUILayout.Button("选择...", EditorStyles.miniButton, GUILayout.Width(60f)))
                    {
                        string defaultDir = string.IsNullOrEmpty(_globalDraft.ActionConfigRoot) ? Application.dataPath : _globalDraft.ActionConfigRoot;
                        string selected = EditorUtility.OpenFolderPanel("选择动作资产公共根目录", defaultDir, "");
                        if (!string.IsNullOrEmpty(selected))
                        {
                            selected = selected.Replace('\\', '/');
                            int assetsIdx = selected.IndexOf("/Assets", StringComparison.OrdinalIgnoreCase);
                            if (assetsIdx >= 0) _globalDraft.ActionConfigRoot = selected.Substring(assetsIdx + 1);
                            else if (selected.StartsWith("Assets", StringComparison.OrdinalIgnoreCase)) _globalDraft.ActionConfigRoot = selected;
                            else EditorUtility.DisplayDialog("提示", "所选目录必须位于 Unity 工程的 Assets 目录下！", "确定");
                            GUI.FocusControl(null);
                        }
                    }
                }

                // 2. 动作命名模板
                using (new EditorGUILayout.HorizontalScope())
                {
                    var tplContent = new GUIContent("动作命名模板", "支持占位符：{Category} 分类, {WorkspaceName} 工作区名, {Name} 完整源名称, {FilterName} 去工作区前缀的名称（保留大小写）, {Id} 动作ID");
                    _globalDraft.NamingTemplate = EditorGUILayout.TextField(tplContent, _globalDraft.NamingTemplate);
                    if (GUILayout.Button("恢复默认", EditorStyles.miniButton, GUILayout.Width(70f)))
                    {
                        _globalDraft.NamingTemplate = ActionWorkbenchSettings.DefaultNamingTemplate;
                        GUI.FocusControl(null);
                    }
                }

                // 动态实时预览示例
                string samplePreview;
                try
                {
                    var dummySource = new ActionSourceItem(1001, "Attack");
                    samplePreview = ActionContentMapper.ExpectedFileName(dummySource, context?.Workspace, _globalDraft.NamingTemplate);
                }
                catch
                {
                    samplePreview = "模板格式有误";
                }

                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label("动态预览示例:", EditorStyles.miniBoldLabel, GUILayout.Width(85f));
                    GUILayout.Label($"{samplePreview}.asset", EditorStyles.miniLabel);
                    GUILayout.FlexibleSpace();
                    GUILayout.Label("可用占位符: {Category}、{WorkspaceName}、{Name}、{Id}", EditorStyles.miniLabel);
                }

                EditorGUILayout.Space(4f);

                // 3. 默认冲突策略
                var conflictContent = new GUIContent("默认冲突策略", "当目标资产文件已存在时的默认处理规则：跳过已有或覆盖同步");
                _globalDraft.DefaultConflictPolicy = (ActionConflictPolicy)EditorGUILayout.EnumPopup(conflictContent, _globalDraft.DefaultConflictPolicy);

                EditorGUILayout.Space(8f);

                // 操作按钮
                using (new EditorGUILayout.HorizontalScope())
                {
                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.25f, 0.75f, 0.45f, 1f);
                    if (GUILayout.Button("💾 保存全局配置", GUILayout.Width(130f), GUILayout.Height(26f)))
                    {
                        string root = _globalDraft.ActionConfigRoot?.Replace('\\', '/').TrimEnd('/');
                        if (string.IsNullOrEmpty(root) || (!root.StartsWith("Assets", StringComparison.OrdinalIgnoreCase) && root != "Assets"))
                        {
                            EditorUtility.DisplayDialog("提示", "动作资产根目录必须是以 Assets 开头的项目相对路径！", "确定");
                        }
                        else
                        {
                            settings.Global.ActionConfigRoot = root;
                            settings.Global.NamingTemplate = _globalDraft.NamingTemplate;
                            settings.Global.DefaultConflictPolicy = _globalDraft.DefaultConflictPolicy;
                            settings.Global.GlobalSources = new List<ActionContentSourceAsset>(_globalDraft.GlobalSources ?? new List<ActionContentSourceAsset>());
                            settings.Global.DefaultSource = _globalDraft.DefaultSource;
                            settings.SaveSettings();
                            context.Refresh();
                            EditorUtility.DisplayDialog("提示", "工作区全局配置已安全保存！", "确定");
                        }
                    }
                    GUI.backgroundColor = prevBg;

                    if (GUILayout.Button("恢复默认", GUILayout.Width(90f), GUILayout.Height(26f)))
                    {
                        if (EditorUtility.DisplayDialog("重置确认", "确定要将全局配置恢复为系统默认基准值吗？", "确定", "取消"))
                        {
                            _globalDraft = new ActionGlobalWorkbenchConfig();
                        }
                    }
                }

                EditorGUIUtility.labelWidth = oldLabelWidth;
            }
            WorkbenchUIStyles.EndCard();

            EditorGUILayout.Space(6f);

            // 卡片 2：工作区全局数据源列表管理（迁移自角色覆盖，支持设置默认、不同颜色高亮与集成操作菜单）
            DrawGlobalSourcesCard(context, settings);
        }

        private void DrawGlobalSourcesCard(WorkbenchContext context, ActionWorkbenchSettings settings)
        {
            WorkbenchUIStyles.BeginCard("全局数据源列表管理");
            {
                EditorGUILayout.HelpBox("集中管理所有角色可共享的动作数据源 (ScriptableObject)。支持将特定数据源设为全局默认，未独立覆盖的角色将自动继承全局默认数据源。", MessageType.None);
                EditorGUILayout.Space(4f);

                _globalDraft.GlobalSources ??= new List<ActionContentSourceAsset>();

                float rowHeight = WorkbenchUIStyles.FixedRowHeight;

                // 1. 表头（严格死锁管线、全部水平垂直居中）
                WorkbenchUIStyles.BeginTableHeader();
                {
                    WorkbenchUIStyles.DrawHeaderCell("#", 36f, TextAnchor.MiddleCenter);
                    WorkbenchUIStyles.DrawHeaderCell("数据源名称", 200f, TextAnchor.MiddleCenter);
                    WorkbenchUIStyles.DrawHeaderCell("资产类型", 130f, TextAnchor.MiddleCenter);
                    WorkbenchUIStyles.DrawHeaderCell("条目总数", 90f, TextAnchor.MiddleCenter);
                    WorkbenchUIStyles.DrawHeaderCell("默认状态", 110f, TextAnchor.MiddleCenter);
                    GUILayout.FlexibleSpace();
                    WorkbenchUIStyles.DrawHeaderCell("操作", 70f, TextAnchor.MiddleCenter);
                }
                WorkbenchUIStyles.EndTableHeader();

                if (_globalDraft.GlobalSources.Count == 0)
                {
                    EditorGUILayout.HelpBox("当前全局暂无数据源，请在下方添加已有 SO 或新建数据源资产。", MessageType.Info);
                }
                else
                {
                    for (int i = 0; i < _globalDraft.GlobalSources.Count; i++)
                    {
                        var src = _globalDraft.GlobalSources[i];
                        if (src == null) continue;

                        bool isDefault = (_globalDraft.DefaultSource == src);

                        WorkbenchUIStyles.BeginTableRow(i, rowHeight);
                        {
                            // # 序号：36px 居中
                            WorkbenchUIStyles.DrawTextCell((i + 1).ToString(), 36f, rowHeight, TextAnchor.MiddleCenter);

                            // 数据源名称：200px 居中粗体
                            WorkbenchUIStyles.DrawTextCell(src.DisplayName, 200f, rowHeight, TextAnchor.MiddleCenter, bold: true);

                            // 资产类型：130px 居中
                            WorkbenchUIStyles.DrawTextCell(src.GetType().Name, 130f, rowHeight, TextAnchor.MiddleCenter);

                            // 条目总数：90px 居中
                            int count = src.GetItems(null)?.Count ?? 0;
                            WorkbenchUIStyles.DrawTextCell($"{count} 项", 90f, rowHeight, TextAnchor.MiddleCenter);

                            // 默认状态：110px 居中，用不同颜色高亮显示！
                            if (isDefault)
                            {
                                WorkbenchUIStyles.DrawBadgeCell("默认数据源", new Color(0.25f, 0.75f, 0.45f, 0.25f), new Color(0.25f, 0.75f, 0.45f, 1f), 110f, rowHeight, badgeWidth: 95f);
                            }
                            else
                            {
                                WorkbenchUIStyles.DrawBadgeCell("备用数据源", new Color(0.5f, 0.5f, 0.5f, 0.15f), new Color(0.5f, 0.5f, 0.5f, 0.4f), 110f, rowHeight, badgeWidth: 95f);
                            }

                            GUILayout.FlexibleSpace();

                            // 操作按钮：集成单一下拉菜单（设为默认、在 Inspector 查看、从全局移除）
                            int currIdx = i;
                            WorkbenchUIStyles.DrawOperationMenuCell(70f, rowHeight, () =>
                            {
                                var menu = new WorkbenchMenuBuilder();

                                if (!isDefault)
                                {
                                    menu.Add("★ 设为全局默认数据源", () =>
                                    {
                                        _globalDraft.DefaultSource = src;
                                        settings.Global.DefaultSource = src;
                                        settings.SaveSettings();
                                        context.Refresh();
                                    });
                                }
                                else
                                {
                                    menu.AddDisabled("✓ 当前已是全局默认");
                                }

                                menu.Add("在 Project 中高亮资产", () =>
                                {
                                    Selection.activeObject = src;
                                    EditorGUIUtility.PingObject(src);
                                });

                                menu.AddSeparator();

                                menu.Add("从全局列表中移除", () =>
                                {
                                    if (EditorUtility.DisplayDialog("移除确认", $"确定要从全局列表中移除数据源 [{src.DisplayName}] 吗？", "确定", "取消"))
                                    {
                                        _globalDraft.GlobalSources.RemoveAt(currIdx);
                                        if (_globalDraft.DefaultSource == src)
                                        {
                                            _globalDraft.DefaultSource = _globalDraft.GlobalSources.FirstOrDefault();
                                        }
                                        settings.Global.GlobalSources = new List<ActionContentSourceAsset>(_globalDraft.GlobalSources);
                                        settings.Global.DefaultSource = _globalDraft.DefaultSource;
                                        settings.SaveSettings();
                                        context.Refresh();
                                    }
                                });

                                menu.ShowAsContext();
                            });
                        }
                        WorkbenchUIStyles.EndTableRow();
                    }
                }

                EditorGUILayout.Space(6f);

                // 底部操作区：添加已有数据源与新建数据源 SO
                using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                {
                    GUILayout.Label("添加已有数据源:", EditorStyles.miniBoldLabel, GUILayout.Width(100f));
                    _newGlobalSourceInput = (ActionContentSourceAsset)EditorGUILayout.ObjectField(_newGlobalSourceInput, typeof(ActionContentSourceAsset), false);

                    if (GUILayout.Button("+ 添加至全局", EditorStyles.miniButton, GUILayout.Width(90f)))
                    {
                        if (_newGlobalSourceInput == null)
                        {
                            EditorUtility.DisplayDialog("提示", "请先选择或拖入一个 ActionContentSourceAsset 资产！", "确定");
                        }
                        else if (_globalDraft.GlobalSources.Contains(_newGlobalSourceInput))
                        {
                            EditorUtility.DisplayDialog("提示", $"全局列表中已存在该数据源：{_newGlobalSourceInput.DisplayName}", "确定");
                        }
                        else
                        {
                            _globalDraft.GlobalSources.Add(_newGlobalSourceInput);
                            if (_globalDraft.DefaultSource == null)
                            {
                                _globalDraft.DefaultSource = _newGlobalSourceInput;
                            }
                            settings.Global.GlobalSources = new List<ActionContentSourceAsset>(_globalDraft.GlobalSources);
                            settings.Global.DefaultSource = _globalDraft.DefaultSource;
                            settings.SaveSettings();
                            _newGlobalSourceInput = null;
                            context.Refresh();
                        }
                    }

                    if (GUILayout.Button("📄 新建数据源 SO", EditorStyles.miniButton, GUILayout.Width(110f)))
                    {
                        CreateNewGlobalContentCatalog(_globalDraft, settings, context);
                    }
                }

                // 拖拽区域
                Rect dropRect = GUILayoutUtility.GetRect(0f, 26f, GUILayout.ExpandWidth(true));
                GUI.Box(dropRect, "可将 ActionContentSourceAsset 资产拖拽至此快速添加至全局", EditorStyles.helpBox);
                HandleDragAndDropGlobalSources(dropRect, _globalDraft, settings, context);
            }
            WorkbenchUIStyles.EndCard();
        }

        // ═══════════════════════════════════════════════════════════════════
        //  子页面 1：角色差异化覆盖 (Character Override)
        // ═══════════════════════════════════════════════════════════════════

        private void DrawCharacterOverridePanel(WorkbenchContext context)
        {
            if (context?.Workspace == null)
            {
                EditorGUILayout.HelpBox("请先在顶部选择一个具体角色/工作区，方可配置该角色的差异化覆盖。", MessageType.Info);
                return;
            }

            var settings = ActionWorkbenchSettings.instance;
            string currentWsId = context.Workspace.Id;
            DrawTimelineWorkspace?.Invoke(currentWsId);

            if (_wsDraft == null || _loadedWsId != currentWsId)
            {
                _loadedWsId = currentWsId;
                var exist = settings.Get(context.Workspace, true);
                _wsDraft = new ActionWorkspaceSettings
                {
                    WorkspaceId = exist.WorkspaceId,
                    ActionDirectory = exist.ActionDirectory,
                    NamingTemplate = exist.NamingTemplate,
                    Sources = new List<ActionContentSourceAsset>(exist.Sources)
                };
            }

            // 卡片 1：角色差异化覆盖主表单
            WorkbenchUIStyles.BeginCard($"角色差异化覆盖：{context.Workspace.DisplayName} ({context.Workspace.Id})");
            {
                float oldLabelWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 140f;

                // 1. 动作资产目录覆盖
                EditorGUILayout.BeginHorizontal();
                {
                    var labelContent = new GUIContent("动作目录覆盖", "覆盖默认动作相对路径；留空则自动继承全局规则");
                    _wsDraft.ActionDirectory = EditorGUILayout.TextField(labelContent, _wsDraft.ActionDirectory);

                    if (GUILayout.Button("选择...", EditorStyles.miniButton, GUILayout.Width(50f)))
                    {
                        string defaultDir = string.IsNullOrEmpty(_wsDraft.ActionDirectory) ? Application.dataPath : _wsDraft.ActionDirectory;
                        string selected = EditorUtility.OpenFolderPanel("选择动作资产目录", defaultDir, "");
                        if (!string.IsNullOrEmpty(selected))
                        {
                            selected = selected.Replace('\\', '/');
                            int assetsIdx = selected.IndexOf("/Assets", StringComparison.OrdinalIgnoreCase);
                            if (assetsIdx >= 0) _wsDraft.ActionDirectory = selected.Substring(assetsIdx + 1);
                            else if (selected.StartsWith("Assets", StringComparison.OrdinalIgnoreCase)) _wsDraft.ActionDirectory = selected;
                            else EditorUtility.DisplayDialog("提示", "所选目录必须位于 Unity 工程的 Assets 目录下！", "确定");
                            GUI.FocusControl(null);
                        }
                    }

                    if (GUILayout.Button("定位", EditorStyles.miniButton, GUILayout.Width(40f)))
                    {
                        if (!string.IsNullOrEmpty(_wsDraft.ActionDirectory))
                        {
                            var folder = AssetDatabase.LoadAssetAtPath<UnityEngine.Object>(_wsDraft.ActionDirectory);
                            if (folder != null) { Selection.activeObject = folder; EditorGUIUtility.PingObject(folder); }
                        }
                    }

                    bool hasDirOverride = !string.IsNullOrWhiteSpace(_wsDraft.ActionDirectory);
                    DrawSourceBadge(hasDirOverride ? "角色覆盖" : "继承全局", hasDirOverride);
                }
                EditorGUILayout.EndHorizontal();

                // 2. 命名模板覆盖
                EditorGUILayout.BeginHorizontal();
                {
                    var labelContent = new GUIContent("命名模板覆盖", "覆盖全局动作命名模板；留空则自动继承全局规则");
                    _wsDraft.NamingTemplate = EditorGUILayout.TextField(labelContent, _wsDraft.NamingTemplate);
                    bool hasTplOverride = !string.IsNullOrWhiteSpace(_wsDraft.NamingTemplate);
                    DrawSourceBadge(hasTplOverride ? "角色覆盖" : "继承全局", hasTplOverride);
                }
                EditorGUILayout.EndHorizontal();

                EditorGUILayout.Space(6f);

                // 3. 数据源覆盖（单一引用框，只能从已添加到全局的数据源中选择，无任何多余增删定位按钮）
                EditorGUILayout.LabelField("数据源覆盖", EditorStyles.boldLabel);

                var globalSources = settings.Global.GlobalSources != null
                    ? settings.Global.GlobalSources.Where(s => s != null).ToList()
                    : new List<ActionContentSourceAsset>();
                string defaultSourceName = settings.Global.DefaultSource != null 
                    ? settings.Global.DefaultSource.DisplayName 
                    : "未设置";

                List<string> sourceOptions = new List<string> { $"继承全局默认 (默认: {defaultSourceName})" };
                for (int i = 0; i < globalSources.Count; i++)
                {
                    sourceOptions.Add($"{globalSources[i].DisplayName} ({globalSources[i].name})");
                }

                int currentSourceIdx = 0;
                if (_wsDraft.CustomSource != null)
                {
                    int foundIdx = globalSources.IndexOf(_wsDraft.CustomSource);
                    if (foundIdx >= 0)
                    {
                        currentSourceIdx = foundIdx + 1;
                    }
                    else
                    {
                        sourceOptions.Add($"{_wsDraft.CustomSource.DisplayName} (未在全局列表)");
                        currentSourceIdx = sourceOptions.Count - 1;
                    }
                }

                using (new EditorGUILayout.HorizontalScope(GUILayout.Height(24f)))
                {
                    var labelContent = new GUIContent("数据源选择", "从已登记的全局数据源中为当前角色指定内容数据源；选“继承全局默认”则不进行角色差异化覆盖。");
                    int newSourceIdx = EditorGUILayout.Popup(labelContent, currentSourceIdx, sourceOptions.ToArray());
                    if (newSourceIdx != currentSourceIdx)
                    {
                        if (newSourceIdx == 0)
                        {
                            _wsDraft.CustomSource = null;
                        }
                        else if (newSourceIdx <= globalSources.Count)
                        {
                            _wsDraft.CustomSource = globalSources[newSourceIdx - 1];
                        }
                    }

                    bool hasSourceOverride = (_wsDraft.CustomSource != null);
                    DrawSourceBadge(hasSourceOverride ? "角色覆盖" : "继承全局", hasSourceOverride);
                }

                // 只读简明数据源详情
                var effectiveSource = _wsDraft.CustomSource ?? settings.Global.DefaultSource;
                if (effectiveSource != null)
                {
                    int count = effectiveSource.GetItems(context.Workspace)?.Count ?? 0;
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                    {
                        GUILayout.Label("当前生效数据源:", EditorStyles.miniBoldLabel, GUILayout.Width(100f));
                        GUILayout.Label(effectiveSource.DisplayName, EditorStyles.miniLabel);
                        GUILayout.FlexibleSpace();
                        GUILayout.Label($"包含动作项: {count} 条", EditorStyles.miniLabel);
                    }
                }
                else
                {
                    EditorGUILayout.HelpBox("当前角色既未配置差异化数据源，全局也未设置有效默认数据源。请在“工作区全局配置”子页面中添加数据源并设为默认。", MessageType.Warning);
                }

                EditorGUILayout.Space(8f);

                // 操作按钮
                using (new EditorGUILayout.HorizontalScope())
                {
                    Color prevBg = GUI.backgroundColor;
                    GUI.backgroundColor = new Color(0.25f, 0.75f, 0.45f, 1f);
                    if (GUILayout.Button("💾 保存角色覆盖", GUILayout.Width(130f), GUILayout.Height(26f)))
                    {
                        var real = settings.Get(context.Workspace, true);
                        real.ActionDirectory = _wsDraft.ActionDirectory?.Replace('\\', '/').TrimEnd('/');
                        real.NamingTemplate = _wsDraft.NamingTemplate?.Trim();
                        real.CustomSource = _wsDraft.CustomSource;
                        settings.SaveSettings();
                        context.Refresh();
                        EditorUtility.DisplayDialog("提示", $"已保存角色 [{context.Workspace.DisplayName}] 的差异化覆盖配置！", "确定");
                    }
                    GUI.backgroundColor = prevBg;

                    if (GUILayout.Button("清除覆盖并恢复继承", GUILayout.Width(150f), GUILayout.Height(26f)))
                    {
                        if (EditorUtility.DisplayDialog("确认", $"确定要删除角色 [{context.Workspace.DisplayName}] 的所有覆盖并恢复全局继承吗？", "确定", "取消"))
                        {
                            var real = settings.Get(context.Workspace, true);
                            real.ActionDirectory = string.Empty;
                            real.NamingTemplate = string.Empty;
                            real.CustomSource = null;
                            _wsDraft.ActionDirectory = string.Empty;
                            _wsDraft.NamingTemplate = string.Empty;
                            _wsDraft.CustomSource = null;
                            settings.SaveSettings();
                            context.Refresh();
                        }
                    }
                }

                EditorGUIUtility.labelWidth = oldLabelWidth;
            }
            WorkbenchUIStyles.EndCard();

            EditorGUILayout.Space(6f);

            // 卡片 2：实时生效路径解析预览卡片（对照旧版图 2）
            DrawLivePreviewCard(context, settings);
        }

        private static void DrawLivePreviewCard(WorkbenchContext context, ActionWorkbenchSettings settings)
        {
            WorkbenchUIStyles.BeginCard("实时生效路径解析预览");
            {
                var effective = settings.ResolveEffective(context.Workspace);

                DrawReadOnlyField("最终动作目录", effective.ActionDirectory, effective.IsActionDirOverridden ? "角色差异化覆盖" : "继承工作区全局");

                string samplePreview;
                try
                {
                    var dummySource = new ActionSourceItem(1001, "Attack");
                    samplePreview = ActionContentMapper.ExpectedFileName(dummySource, context.Workspace, effective.NamingTemplate);
                }
                catch
                {
                    samplePreview = "模板格式有误";
                }

                DrawReadOnlyField("最终命名模板", $"{effective.NamingTemplate}  (示例: {samplePreview}.asset)",
                    effective.IsNamingTemplateOverridden ? "角色差异化覆盖" : "继承工作区全局");

                string sourceDisplay = effective.PrimarySource != null 
                    ? $"{effective.PrimarySource.DisplayName} ({effective.PrimarySource.name})" 
                    : "未配置数据源";
                string sourceBadge = effective.IsSourceOverridden ? "角色差异化覆盖" : "继承工作区全局";
                DrawReadOnlyField("最终生效数据源", sourceDisplay, sourceBadge);
                DrawReadOnlyField("最终冲突策略", effective.ConflictPolicy.ToString(), "继承工作区全局");
            }
            WorkbenchUIStyles.EndCard();
        }

        private static void DrawReadOnlyField(string label, string value, string sourceText, float fixedWidth = 500f)
        {
            using (new EditorGUILayout.HorizontalScope(GUILayout.Height(20f)))
            {
                GUILayout.Label(label, EditorStyles.miniBoldLabel, GUILayout.Width(140f));
                EditorGUILayout.SelectableLabel(value ?? string.Empty, EditorStyles.miniLabel, GUILayout.Width(fixedWidth), GUILayout.Height(18f));
                GUILayout.FlexibleSpace();
                bool isOverride = sourceText.Contains("覆盖");
                DrawSourceBadge(sourceText, isOverride);
            }
        }

        private static void DrawSourceBadge(string text, bool isOverride)
        {
            var rect = GUILayoutUtility.GetRect(110f, 18f, GUILayout.Width(110f), GUILayout.Height(18f));
            Color bg = isOverride ? new Color(0.25f, 0.55f, 0.95f, 0.22f) : new Color(0.35f, 0.75f, 0.45f, 0.22f);
            Color border = isOverride ? new Color(0.25f, 0.55f, 0.95f, 1f) : new Color(0.35f, 0.75f, 0.45f, 1f);
            EditorGUI.DrawRect(rect, bg);
            EditorGUI.DrawRect(new Rect(rect.x, rect.y, 3f, rect.height), border);
            GUI.Label(rect, text, WorkbenchUIStyles.BadgeStyle);
        }

        // ═══════════════════════════════════════════════════════════════════
        //  子页面 2：角色工作区管理 (Workspace Management)
        // ═══════════════════════════════════════════════════════════════════

        private void DrawWorkspaceManagementPanel(WorkbenchContext context, IReadOnlyList<WorkbenchSettingsSection> sections)
        {
            // 卡片 1：角色工作区管理（标题右侧单加号按钮展开新建表单，删除一键初始化按钮）
            WorkbenchUIStyles.BeginCard("角色工作区管理", () =>
            {
                Color prevBg = GUI.backgroundColor;
                if (_showCreateForm) GUI.backgroundColor = new Color(0.35f, 0.75f, 0.45f, 1f);
                if (GUILayout.Button(new GUIContent("+", "新建角色工作区"), EditorStyles.miniButton, GUILayout.Width(28f), GUILayout.Height(18f)))
                {
                    _showCreateForm = !_showCreateForm;
                    GUI.FocusControl(null);
                }
                GUI.backgroundColor = prevBg;
            });
            {
                // 1. 新建工作区表单（折叠展示）
                if (_showCreateForm)
                {
                    DrawCreateWorkspaceForm(_catalog, context.Refresh);
                    EditorGUILayout.Space(6f);
                }

                // 2. 工作区表格展示与编辑
                DrawWorkspaceListTable(_catalog, context, context.Refresh);
            }
            WorkbenchUIStyles.EndCard();

            EditorGUILayout.Space(6f);

            // 卡片 2：工作区分类管理（迁移自全局配置，标题右侧加号按钮弹出小面板，输入新分类并带重复校验）
            DrawWorkspaceCategoriesCard(context);
        }

        private void DrawWorkspaceCategoriesCard(WorkbenchContext context)
        {
            WorkbenchUIStyles.BeginCard("工作区分类管理 (Categories)", () =>
            {
                Color prevBg = GUI.backgroundColor;
                if (_showAddCategoryPanel) GUI.backgroundColor = new Color(0.35f, 0.75f, 0.45f, 1f);
                if (GUILayout.Button(new GUIContent("+", "添加新分类"), EditorStyles.miniButton, GUILayout.Width(28f), GUILayout.Height(18f)))
                {
                    _showAddCategoryPanel = !_showAddCategoryPanel;
                    GUI.FocusControl(null);
                }
                GUI.backgroundColor = prevBg;
            });
            {
                EditorGUILayout.HelpBox("分类用于对角色/实体工作区进行顶层归类（例如 Role、Monster、Common、Sample 等）。", MessageType.None);
                EditorGUILayout.Space(4f);

                // 弹出的小面板：输入新分类名称（带重复校验）
                if (_showAddCategoryPanel)
                {
                    using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                    {
                        GUILayout.Label("新分类名称:", EditorStyles.miniBoldLabel, GUILayout.Width(75f));
                        _newCategoryInput = EditorGUILayout.TextField(_newCategoryInput, GUILayout.Width(180f));

                        if (GUILayout.Button("确认添加", EditorStyles.miniButton, GUILayout.Width(70f)))
                        {
                            if (string.IsNullOrWhiteSpace(_newCategoryInput))
                            {
                                EditorUtility.DisplayDialog("提示", "分类名称不能为空！", "确定");
                            }
                            else
                            {
                                string trimmed = _newCategoryInput.Trim();
                                if (_catalog.Categories.Contains(trimmed, StringComparer.OrdinalIgnoreCase))
                                {
                                    EditorUtility.DisplayDialog("提示", $"已存在相同的分类: {trimmed}", "确定");
                                }
                                else
                                {
                                    _catalog.Categories.Add(trimmed);
                                    Save(_catalog);
                                    _newCategoryInput = string.Empty;
                                    _showAddCategoryPanel = false;
                                    context.Refresh();
                                }
                            }
                        }

                        if (GUILayout.Button("取消", EditorStyles.miniButton, GUILayout.Width(50f)))
                        {
                            _showAddCategoryPanel = false;
                            _newCategoryInput = string.Empty;
                            GUI.FocusControl(null);
                        }
                    }
                    EditorGUILayout.Space(4f);
                }

                float rowHeight = WorkbenchUIStyles.FixedRowHeight;

                // 1. 表头（严格死锁、全部水平垂直居中）
                WorkbenchUIStyles.BeginTableHeader();
                {
                    WorkbenchUIStyles.DrawHeaderCell("#", 36f, TextAnchor.MiddleCenter);
                    WorkbenchUIStyles.DrawHeaderCell("分类名称", 200f, TextAnchor.MiddleCenter);
                    WorkbenchUIStyles.DrawHeaderCell("引用此分类的工作区数", 180f, TextAnchor.MiddleCenter);
                    GUILayout.FlexibleSpace();
                    WorkbenchUIStyles.DrawHeaderCell("操作", 70f, TextAnchor.MiddleCenter);
                }
                WorkbenchUIStyles.EndTableHeader();

                // 2. 表格内容
                for (int i = 0; i < _catalog.Categories.Count; i++)
                {
                    string cat = _catalog.Categories[i];
                    int count = _catalog.Workspaces.Count(w => string.Equals(w.Category, cat, StringComparison.OrdinalIgnoreCase));
                    bool isRenamingThis = string.Equals(_renamingCategory, cat, StringComparison.OrdinalIgnoreCase);

                    WorkbenchUIStyles.BeginTableRow(i, rowHeight);
                    {
                        // # 序号：36px 严格居中
                        WorkbenchUIStyles.DrawTextCell((i + 1).ToString(), 36f, rowHeight, TextAnchor.MiddleCenter);

                        // 分类名称：200px 严格居中粗体
                        WorkbenchUIStyles.DrawTextCell(cat, 200f, rowHeight, TextAnchor.MiddleCenter, bold: true);

                        // 引用工作区数：180px 严格居中
                        WorkbenchUIStyles.DrawTextCell($"{count} 个工作区", 180f, rowHeight, TextAnchor.MiddleCenter);

                        GUILayout.FlexibleSpace();

                        // 操作按钮：70px 严格居中单一下拉菜单（完全可交互，绝无禁用死按钮）
                        WorkbenchUIStyles.DrawOperationMenuCell(70f, rowHeight, () =>
                        {
                            var menu = new WorkbenchMenuBuilder();

                            if (count > 0)
                            {
                                var matched = _catalog.Workspaces
                                    .Where(w => string.Equals(w.Category, cat, StringComparison.OrdinalIgnoreCase))
                                    .Select(w => w.DisplayName);
                                string wsList = string.Join("、", matched);
                                menu.Add($"查看关联角色 ({count} 个)...", () =>
                                {
                                    EditorUtility.DisplayDialog("关联工作区", $"当前分类 [{cat}] 正被以下 {count} 个工作区引用：\n\n{wsList}", "确定");
                                });
                            }
                            else
                            {
                                menu.AddDisabled("当前暂无角色引用此分类");
                            }

                            menu.AddSeparator();

                            menu.Add("重命名分类...", () =>
                            {
                                _renamingCategory = cat;
                                _renameCategoryInput = cat;
                            });

                            if (count == 0)
                            {
                                menu.Add("删除分类", () =>
                                {
                                    if (EditorUtility.DisplayDialog("删除分类", $"确定要删除未被引用的分类 [{cat}] 吗？", "确定", "取消"))
                                    {
                                        _catalog.Categories.Remove(cat);
                                        Save(_catalog);
                                        context.Refresh();
                                    }
                                });
                            }
                            else
                            {
                                menu.Add("强制删除分类 (置空工作区分类)...", () =>
                                {
                                    if (EditorUtility.DisplayDialog("危险删除", $"分类 [{cat}] 正在被 {count} 个工作区引用！\n删除后这些工作区的分类将被清除为未分类。\n确定要继续删除吗？", "确定删除", "取消"))
                                    {
                                        foreach (var w in _catalog.Workspaces)
                                        {
                                            if (string.Equals(w.Category, cat, StringComparison.OrdinalIgnoreCase))
                                            {
                                                w.Category = string.Empty;
                                            }
                                        }
                                        _catalog.Categories.Remove(cat);
                                        Save(_catalog);
                                        context.Refresh();
                                    }
                                });
                            }

                            menu.ShowAsContext();
                        });
                    }
                    WorkbenchUIStyles.EndTableRow();

                    // 内联重命名输入框
                    if (isRenamingThis)
                    {
                        using (new EditorGUILayout.HorizontalScope(EditorStyles.helpBox))
                        {
                            GUILayout.Label("重命名为:", EditorStyles.miniBoldLabel, GUILayout.Width(65f));
                            _renameCategoryInput = EditorGUILayout.TextField(_renameCategoryInput, GUILayout.Width(160f));

                            if (GUILayout.Button("保存并联动工作区", EditorStyles.miniButton, GUILayout.Width(130f)))
                            {
                                string newCat = _renameCategoryInput?.Trim();
                                if (string.IsNullOrEmpty(newCat))
                                {
                                    EditorUtility.DisplayDialog("提示", "分类名称不能为空！", "确定");
                                }
                                else if (_catalog.Categories.Any(c => !string.Equals(c, cat, StringComparison.OrdinalIgnoreCase) && string.Equals(c, newCat, StringComparison.OrdinalIgnoreCase)))
                                {
                                    EditorUtility.DisplayDialog("提示", $"已存在名为 [{newCat}] 的分类！", "确定");
                                }
                                else
                                {
                                    int idx = _catalog.Categories.IndexOf(cat);
                                    if (idx >= 0) _catalog.Categories[idx] = newCat;

                                    // 联动更新所有引用的工作区
                                    foreach (var ws in _catalog.Workspaces)
                                    {
                                        if (string.Equals(ws.Category, cat, StringComparison.OrdinalIgnoreCase))
                                        {
                                            ws.Category = newCat;
                                        }
                                    }

                                    Save(_catalog);
                                    _renamingCategory = null;
                                    context.Refresh();
                                }
                            }

                            if (GUILayout.Button("取消", EditorStyles.miniButton, GUILayout.Width(50f)))
                            {
                                _renamingCategory = null;
                            }
                        }
                    }
                }
            }
            WorkbenchUIStyles.EndCard();
        }

        private void DrawCreateWorkspaceForm(WorkspaceCatalog sharedData, Action onRequireRefresh)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            {
                EditorGUILayout.LabelField("新增角色工作区", EditorStyles.boldLabel);

                float oldWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 120f;

                // 1. 分类下拉列表（Popup）
                int selectedCat = EditorGUILayout.Popup(new GUIContent("工作区分类", "选择工作区所属的顶层分类"), _newWsCatIndex, CategoryOptions);
                if (selectedCat != _newWsCatIndex)
                {
                    string oldCat = CategoryOptions[_newWsCatIndex];
                    string newCat = CategoryOptions[selectedCat];
                    _newWsCatIndex = selectedCat;

                    // 联动机制：若默认值未被用户修改，自动切换对应分类前缀
                    string oldDefaultId = $"{oldCat}_NewCharacter";
                    string newDefaultId = $"{newCat}_NewCharacter";
                    if (string.IsNullOrEmpty(_newWsId) || _newWsId == oldDefaultId)
                    {
                        _newWsId = newDefaultId;
                    }

                    string oldDefaultFolder = $"{oldCat}/NewCharacter";
                    string newDefaultFolder = $"{newCat}/NewCharacter";
                    if (string.IsNullOrEmpty(_newWsFolderName) || _newWsFolderName == oldDefaultFolder)
                    {
                        _newWsFolderName = newDefaultFolder;
                    }
                }

                // 2. 唯一标识
                _newWsId = EditorGUILayout.TextField(new GUIContent("唯一标识", "工作区全局唯一键，例如 Role_Ellen"), _newWsId);

                // 3. 显示名称
                _newWsDisplayName = EditorGUILayout.TextField(new GUIContent("显示名称", "在界面中呈现的角色名称，例如 艾莲"), _newWsDisplayName);

                // 4. 相对目录
                _newWsFolderName = EditorGUILayout.TextField(new GUIContent("相对目录", "角色资产在工程根目录下的相对文件夹路径，例如 Role/Ellen"), _newWsFolderName);

                _newOrder = EditorGUILayout.IntField("排序", _newOrder);
                _newDescription = EditorGUILayout.TextField("说明", _newDescription);

                // 5. 指定数据源选择（支持使用全局默认或指定特定全局数据源）
                var globalSources = ActionWorkbenchSettings.instance.Global.GlobalSources != null
                    ? ActionWorkbenchSettings.instance.Global.GlobalSources.Where(s => s != null).ToList()
                    : new List<ActionContentSourceAsset>();
                string defaultSourceName = ActionWorkbenchSettings.instance.Global.DefaultSource != null 
                    ? ActionWorkbenchSettings.instance.Global.DefaultSource.DisplayName 
                    : "未设置";

                List<string> sourceOptions = new List<string> { $"使用全局默认数据源 (当前默认: {defaultSourceName})" };
                for (int sIdx = 0; sIdx < globalSources.Count; sIdx++)
                {
                    sourceOptions.Add($"指定数据源: {globalSources[sIdx].DisplayName} ({globalSources[sIdx].name})");
                }

                _newWsSourceIndex = EditorGUILayout.Popup(new GUIContent("指定数据源", "创建工作区时指定其内容数据源；可选择使用全局默认数据源或直接指定全局列表中的某个数据源"), _newWsSourceIndex, sourceOptions.ToArray());

                EditorGUIUtility.labelWidth = oldWidth;

                EditorGUILayout.Space(4f);

                EditorGUILayout.BeginHorizontal();
                {
                    if (GUILayout.Button("确认创建并保存", GUILayout.Width(130f), GUILayout.Height(24f)))
                    {
                        if (string.IsNullOrWhiteSpace(_newWsId) || string.IsNullOrWhiteSpace(_newWsDisplayName))
                        {
                            EditorUtility.DisplayDialog("提示", "工作区唯一标识和显示名称不能为空！", "确定");
                        }
                        else if (sharedData.Workspaces.Any(w => string.Equals(w.Id, _newWsId.Trim(), StringComparison.OrdinalIgnoreCase)))
                        {
                            EditorUtility.DisplayDialog("提示", $"已存在相同唯一标识的工作区: {_newWsId}", "确定");
                        }
                        else
                        {
                            var newDef = new WorkspaceDefinition
                            {
                                Id = _newWsId.Trim(),
                                Category = CategoryOptions[_newWsCatIndex],
                                DisplayName = !string.IsNullOrWhiteSpace(_newWsDisplayName) ? _newWsDisplayName.Trim() : _newWsId.Trim(),
                                FolderName = _newWsFolderName.Trim(),
                                Order = _newOrder,
                                Description = _newDescription
                            };

                            sharedData.Workspaces.Add(newDef);
                            Save(sharedData);

                            // 显式初始化工作区差异化配置：动作目录与命名模板覆盖必须为空，并按选择绑定数据源
                            var wsSettings = ActionWorkbenchSettings.instance.Get(newDef, true);
                            wsSettings.ActionDirectory = string.Empty;
                            wsSettings.NamingTemplate = string.Empty;
                            if (_newWsSourceIndex > 0 && _newWsSourceIndex <= globalSources.Count)
                            {
                                wsSettings.CustomSource = globalSources[_newWsSourceIndex - 1];
                            }
                            else
                            {
                                wsSettings.CustomSource = null;
                            }
                            ActionWorkbenchSettings.instance.SaveSettings();

                            EditorUtility.DisplayDialog("成功", $"已成功创建工作区 [{newDef.DisplayName}]！", "确定");
                            _showCreateForm = false;
                            _newWsCatIndex = 0;
                            _newWsSourceIndex = 0;
                            _newWsId = "Role_NewCharacter";
                            _newWsDisplayName = "新角色";
                            _newWsFolderName = "Role/NewCharacter";
                            onRequireRefresh?.Invoke();
                        }
                    }

                    if (GUILayout.Button("取消", GUILayout.Width(80f), GUILayout.Height(24f)))
                    {
                        _showCreateForm = false;
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndVertical();
        }

        private void DrawWorkspaceListTable(WorkspaceCatalog sharedData, WorkbenchContext context, Action onRequireRefresh)
        {
            float rowHeight = WorkbenchUIStyles.FixedRowHeight;

            WorkbenchUIStyles.BeginTableHeader();
            {
                WorkbenchUIStyles.DrawHeaderCell("#", WorkbenchUIStyles.ColIndexWidth, TextAnchor.MiddleCenter);
                WorkbenchUIStyles.DrawHeaderCell("唯一标识", 240f, TextAnchor.MiddleCenter);
                WorkbenchUIStyles.DrawHeaderCell("分类", 75f, TextAnchor.MiddleCenter);
                WorkbenchUIStyles.DrawHeaderCell("显示名称", 180f, TextAnchor.MiddleCenter);
                WorkbenchUIStyles.DrawHeaderCell("相对目录", 140f, TextAnchor.MiddleCenter);
                GUILayout.FlexibleSpace();
                WorkbenchUIStyles.DrawHeaderCell("操作", 70f, TextAnchor.MiddleCenter);
            }
            WorkbenchUIStyles.EndTableHeader();

            for (int i = 0; i < sharedData.Workspaces.Count; i++)
            {
                var ws = sharedData.Workspaces[i];
                bool isEditingThis = (_editingWsId == ws.Id);
                bool isCurrentActive = context.Workspace != null && ws.Id == context.Workspace.Id;

                Rect rowRect = WorkbenchUIStyles.BeginTableRow(i, rowHeight);
                if (isCurrentActive)
                {
                    EditorGUI.DrawRect(rowRect, new Color(0.18f, 0.32f, 0.22f, 0.45f));
                    EditorGUI.DrawRect(new Rect(rowRect.x, rowRect.y, 3.5f, rowRect.height), new Color(0.25f, 0.75f, 0.42f, 1f));
                }

                // 1. # 序号：水平居中 + 垂直居中（36px）
                WorkbenchUIStyles.DrawTextCell((i + 1).ToString(), WorkbenchUIStyles.ColIndexWidth, rowHeight, TextAnchor.MiddleCenter);

                // 2. 唯一标识：水平居中 + 垂直居中粗体（240px）
                WorkbenchUIStyles.DrawTextCell(ws.Id, 240f, rowHeight, TextAnchor.MiddleCenter, bold: true);

                // 3. 分类：水平居中 + 垂直居中（75px）
                WorkbenchUIStyles.DrawTextCell(string.IsNullOrEmpty(ws.Category) ? "-" : ws.Category, 75f, rowHeight, TextAnchor.MiddleCenter);

                // 4. 显示名称：水平居中 + 垂直居中（180px）
                string displayName = isCurrentActive ? $"{ws.DisplayName} [当前]" : ws.DisplayName;
                Color? nameColor = isCurrentActive ? new Color(0.35f, 0.85f, 0.45f, 1f) : (Color?)null;
                WorkbenchUIStyles.DrawTextCell(displayName, 180f, rowHeight, TextAnchor.MiddleCenter, color: nameColor);

                // 5. 相对目录：水平居中 + 垂直居中（140px）
                WorkbenchUIStyles.DrawTextCell(ws.FolderName ?? string.Empty, 140f, rowHeight, TextAnchor.MiddleCenter);

                GUILayout.FlexibleSpace();

                // 6. 操作按钮：单个集成操作按钮（70px，靠最右侧，几何居中）
                int currentIndex = i;
                WorkbenchUIStyles.DrawOperationMenuCell(70f, rowHeight, () =>
                {
                    var menu = new WorkbenchMenuBuilder();
                    if (isEditingThis)
                    {
                        menu.Add("收起编辑面板", () =>
                        {
                            GUI.FocusControl(null);
                            _editingWsId = null;
                        });
                        }
                        else
                        {
                            menu.Add("编辑工作区信息", () =>
                            {
                                GUI.FocusControl(null);
                                _editingWsId = ws.Id;
                                _editingWorkspaceBaseline = ws.Clone();
                                _editingWsCatIndex = Array.FindIndex(CategoryOptions, c => string.Equals(c, ws.Category, StringComparison.OrdinalIgnoreCase));
                                if (_editingWsCatIndex < 0) _editingWsCatIndex = 0;
                                _editingWsDisplayName = ws.DisplayName;
                                _editingWsFolderName = ws.FolderName ?? string.Empty;
                                _editingOrder = ws.Order;
                                _editingDescription = ws.Description ?? string.Empty;
                            });
                        }

                        menu.Add("一键初始化目录", () =>
                        {
                            var effective = ActionWorkbenchSettings.instance.ResolveEffective(ws);
                            if (!string.IsNullOrEmpty(effective.ActionDirectory))
                            {
                                if (!Directory.Exists(effective.ActionDirectory))
                                {
                                    Directory.CreateDirectory(effective.ActionDirectory);
                                    AssetDatabase.Refresh();
                                }
                                EditorUtility.DisplayDialog("初始化就绪", $"已确保目录就绪：\n{effective.ActionDirectory}", "确定");
                                onRequireRefresh?.Invoke();
                            }
                        });

                        menu.AddSeparator();
                        menu.Add("删除工作区", () =>
                        {
                            if (EditorUtility.DisplayDialog("删除确认", $"确定删除工作区 [{ws.DisplayName}] 吗？", "确定", "取消"))
                            {
                                GUI.FocusControl(null);
                                sharedData.Workspaces.RemoveAt(currentIndex);
                                Save(sharedData);
                                if (_editingWsId == ws.Id) _editingWsId = null;
                                onRequireRefresh?.Invoke();
                            }
                        });
                        menu.ShowAsContext();
                    });
                WorkbenchUIStyles.EndTableRow();

                // 内联编辑表单
                if (isEditingThis)
                {
                    DrawInlineEditWorkspaceForm(ws, sharedData, onRequireRefresh);
                }
            }
        }

        private void DrawInlineEditWorkspaceForm(WorkspaceDefinition ws, WorkspaceCatalog sharedData, Action onRequireRefresh)
        {
            EditorGUILayout.BeginVertical(EditorStyles.helpBox);
            {
                EditorGUILayout.LabelField($"编辑工作区：{ws.DisplayName} ({ws.Id})", EditorStyles.boldLabel);

                float oldWidth = EditorGUIUtility.labelWidth;
                EditorGUIUtility.labelWidth = 110f;

                _editingWsCatIndex = EditorGUILayout.Popup(new GUIContent("工作区分类", "更改工作区所属分类"), _editingWsCatIndex, CategoryOptions);

                GUI.SetNextControlName($"ws_edit_name_{ws.Id}");
                _editingWsDisplayName = EditorGUILayout.TextField(new GUIContent("显示名称", "界面的角色显示名"), _editingWsDisplayName);

                GUI.SetNextControlName($"ws_edit_folder_{ws.Id}");
                _editingWsFolderName = EditorGUILayout.TextField(new GUIContent("相对目录", "各扩展可采用的目录分组，不自动创建或移动资产"), _editingWsFolderName);
                _editingOrder = EditorGUILayout.IntField("排序", _editingOrder);
                _editingDescription = EditorGUILayout.TextField("说明", _editingDescription);

                EditorGUIUtility.labelWidth = oldWidth;

                EditorGUILayout.Space(4f);

                EditorGUILayout.BeginHorizontal();
                {
                    if (GUILayout.Button("保存修改", GUILayout.Width(100f), GUILayout.Height(22f)))
                    {
                        if (string.IsNullOrWhiteSpace(_editingWsDisplayName))
                        {
                            EditorUtility.DisplayDialog("提示", "显示名称不能为空！", "确定");
                        }
                        else if (!MatchesWorkspaceBaseline(ws))
                        {
                            EditorUtility.DisplayDialog("工作区配置已更新", "请重新打开编辑表单后再保存。", "确定");
                            _editingWsId = null;
                        }
                        else
                        {
                            GUI.FocusControl(null);
                            ws.Category = CategoryOptions[_editingWsCatIndex];
                            ws.DisplayName = _editingWsDisplayName.Trim();
                            ws.FolderName = _editingWsFolderName.Trim();
                            ws.Order = _editingOrder;
                            ws.Description = _editingDescription;

                            Save(sharedData);
                            EditorUtility.DisplayDialog("提示", "工作区修改已成功保存！", "确定");
                            _editingWsId = null;
                            onRequireRefresh?.Invoke();
                        }
                    }

                    if (GUILayout.Button("取消", GUILayout.Width(70f), GUILayout.Height(22f)))
                    {
                        GUI.FocusControl(null);
                        _editingWsId = null;
                    }
                }
                EditorGUILayout.EndHorizontal();
            }
            EditorGUILayout.EndVertical();
        }

        private bool MatchesWorkspaceBaseline(WorkspaceDefinition workspace)
        {
            var baseline = _editingWorkspaceBaseline;
            return baseline != null && baseline.Id == workspace.Id && baseline.Category == workspace.Category &&
                baseline.DisplayName == workspace.DisplayName && baseline.FolderName == workspace.FolderName &&
                baseline.Order == workspace.Order && baseline.Description == workspace.Description;
        }

        private static void Save(WorkspaceCatalog catalog)
        {
            foreach (var workspace in catalog.Workspaces)
                if (!workspace.Validate(out string error)) throw new InvalidOperationException(error);
            WorkspaceStore.Save(catalog);
        }

        private static void CreateNewGlobalContentCatalog(ActionGlobalWorkbenchConfig globalDraft, ActionWorkbenchSettings settings, WorkbenchContext context)
        {
            string folder = !string.IsNullOrEmpty(globalDraft.ActionConfigRoot) ? globalDraft.ActionConfigRoot : "Assets";
            if (!Directory.Exists(folder))
            {
                Directory.CreateDirectory(folder);
                AssetDatabase.Refresh();
            }
            string path = $"{folder}/Global_ContentCatalog.asset";
            path = AssetDatabase.GenerateUniqueAssetPath(path);
            var catalog = ScriptableObject.CreateInstance<ActionContentCatalog>();
            AssetDatabase.CreateAsset(catalog, path);
            AssetDatabase.SaveAssets();

            globalDraft.GlobalSources ??= new List<ActionContentSourceAsset>();
            globalDraft.GlobalSources.Add(catalog);
            if (globalDraft.DefaultSource == null)
            {
                globalDraft.DefaultSource = catalog;
            }

            settings.Global.GlobalSources = new List<ActionContentSourceAsset>(globalDraft.GlobalSources);
            settings.Global.DefaultSource = globalDraft.DefaultSource;
            settings.SaveSettings();

            Selection.activeObject = catalog;
            EditorGUIUtility.PingObject(catalog);
            context?.Refresh();
            EditorUtility.DisplayDialog("创建成功", $"已成功创建全局数据源资产并登记到全局列表：\n{path}", "确定");
        }

        private static void HandleDragAndDropGlobalSources(Rect dropRect, ActionGlobalWorkbenchConfig globalDraft, ActionWorkbenchSettings settings, WorkbenchContext context)
        {
            var currentEvent = Event.current;
            if (!dropRect.Contains(currentEvent.mousePosition)) return;

            if (currentEvent.type == EventType.DragUpdated || currentEvent.type == EventType.DragPerform)
            {
                DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
                if (currentEvent.type == EventType.DragPerform)
                {
                    DragAndDrop.AcceptDrag();
                    bool addedAny = false;
                    globalDraft.GlobalSources ??= new List<ActionContentSourceAsset>();

                    foreach (var dragged in DragAndDrop.objectReferences)
                    {
                        if (dragged is ActionContentSourceAsset asset && !globalDraft.GlobalSources.Contains(asset))
                        {
                            globalDraft.GlobalSources.Add(asset);
                            if (globalDraft.DefaultSource == null)
                            {
                                globalDraft.DefaultSource = asset;
                            }
                            addedAny = true;
                        }
                    }

                    if (addedAny)
                    {
                        settings.Global.GlobalSources = new List<ActionContentSourceAsset>(globalDraft.GlobalSources);
                        settings.Global.DefaultSource = globalDraft.DefaultSource;
                        settings.SaveSettings();
                        context?.Refresh();
                    }
                    currentEvent.Use();
                }
            }
        }
    }
}
