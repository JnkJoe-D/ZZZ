using System;
using System.Collections.Generic;
using System.IO;
using ActionSystem.InputSystem;
using UnityEditor;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ActionSystem.Editor
{
    /// <summary>独立管理输入定义与设备 Action 的映射；不修改源 .inputactions。</summary>
    public sealed class ActionInputEditorWindow : EditorWindow
    {
        private sealed class ActionOption
        {
            public InputActionReference Reference;
            public string Map;
            public string Name;
            public string Summary;
        }

        [SerializeField] private InputBindingAsset _asset;
        [SerializeField] private string _selectedId;
        [SerializeField] private List<InputDefinition> _editedDefinitions = new();
        private SerializedObject _serialized;
        private InputBindingValidation _validation;
        private readonly List<ActionOption> _actionOptions = new();
        private Vector2 _listScroll;
        private Vector2 _detailScroll;
        private string _search = string.Empty;
        private string _status;
        private bool _refreshPending;
        [SerializeField] private bool _showSettings;
        private Vector2 _settingsScroll;
        private bool _showGeneration;
        private bool _showGenerationPreview;
        private Vector2 _generationScroll;
        private string _generationPreview;
        private string _generationError;
        private string _generationResult;
        private bool _generationFailed;
        private float _generationPreviewHeight;
        private GUIStyle _titleStyle;
        private GUIStyle _subtitleStyle;

        [MenuItem("Tools/ActionSystem/输入配置", priority = 2010)]
        public static void OpenMenu() => Open(Selection.activeObject as InputBindingAsset);

        public static void Open(InputBindingAsset asset)
        {
            var window = GetWindow<ActionInputEditorWindow>("ActionSystem 输入配置");
            window.minSize = new Vector2(900f, 580f);
            if (asset != null) window.SetAsset(asset);
            window.Show();
        }

        public static void OpenSettings()
        {
            var window = GetWindow<ActionInputEditorWindow>("ActionSystem 输入配置");
            window.minSize = new Vector2(900f, 580f);
            window._showSettings = true;
            window.Show();
        }

        private void OnEnable()
        {
            Undo.undoRedoPerformed += RequestRefresh;
            EditorApplication.projectChanged += RequestRefresh;
            Refresh();
        }

        private void OnDisable()
        {
            Undo.undoRedoPerformed -= RequestRefresh;
            EditorApplication.projectChanged -= RequestRefresh;
            _serialized?.Dispose();
            _serialized = null;
        }

        private void OnFocus() => RequestRefresh();
        private void RequestRefresh()
        {
            _refreshPending = true;
            if (_asset != null) InputEditorContext.Invalidate(_asset);
            Repaint();
        }

        private void SetAsset(InputBindingAsset asset)
        {
            _asset = asset;
            _showSettings = false;
            _selectedId = null;
            _status = null;
            _generationResult = null;
            Refresh();
        }

        private void Refresh()
        {
            _refreshPending = false;
            _serialized?.Dispose();
            _serialized = _asset != null ? new SerializedObject(_asset) : null;
            _validation = InputBindingValidation.Analyze(_asset);
            _actionOptions.Clear();
            _generationPreview = null;
            _generationError = null;
            if (_asset == null) return;
            if (_asset.GenerateAccessClass)
            {
                InputAccessCodeGenerator.TryBuild(_asset, out _generationPreview, out _generationError);
                _generationPreviewHeight = (_generationPreview?.Split('\n').Length ?? 1) *
                    EditorGUIUtility.singleLineHeight + 10f;
            }
            if (FindSelectedIndex() < 0 && _asset.Bindings.Count > 0)
                _selectedId = _asset.Bindings[0]?.EntryId;
            var source = _asset.EditorSourceAsset;
            if (source == null) return;
            // Input System 导入器为每个 Action 创建持久子资产；忽略旧版兼容隐藏副本。
            var references = new Dictionary<Guid, InputActionReference>();
            foreach (var item in AssetDatabase.LoadAllAssetsAtPath(AssetDatabase.GetAssetPath(source)))
                if (item is InputActionReference reference && reference.action != null &&
                    (reference.hideFlags & HideFlags.HideInHierarchy) == 0)
                    references[reference.action.id] = reference;
            foreach (var map in source.actionMaps)
                foreach (var action in map.actions)
                {
                    if (!references.TryGetValue(action.id, out var reference)) continue;
                    _actionOptions.Add(new ActionOption
                    {
                        Reference = reference, Map = map.name, Name = action.name,
                        Summary = $"{action.type} · {action.expectedControlType} · " +
                            (string.IsNullOrEmpty(action.interactions) ? "交互见绑定配置" : action.interactions)
                    });
                }
        }

        private void OnGUI()
        {
            if (_refreshPending && Event.current.type == EventType.Layout) Refresh();
            _titleStyle ??= new GUIStyle(EditorStyles.boldLabel) { fontSize = 18 };
            _subtitleStyle ??= new GUIStyle(EditorStyles.miniLabel) { wordWrap = true };
            DrawToolbar();
            if (_showSettings) { DrawSettings(); return; }
            if (_asset == null)
            {
                EditorGUILayout.Space(24f);
                EditorGUILayout.LabelField("配置一次输入，复用于动作路由", _titleStyle);
                EditorGUILayout.HelpBox("创建或打开输入绑定集，再选择已有的 .inputactions。输入定义、普通输入和长按映射在此集中管理。", MessageType.Info);
                if (GUILayout.Button("创建输入绑定集", GUILayout.Width(180f), GUILayout.Height(30f))) CreateBindingAsset();
                return;
            }
            DrawSource();
            using (new EditorGUILayout.HorizontalScope())
            {
                DrawList();
                DrawDetails();
            }
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
                GUILayout.Label(_status ?? "修改支持撤销；移除绑定会保留原输入定义资产。", EditorStyles.miniLabel);
        }

        private void DrawToolbar()
        {
            using (new EditorGUILayout.HorizontalScope(EditorStyles.toolbar))
            {
                _showSettings = GUILayout.Toolbar(_showSettings ? 1 : 0, new[] { "输入配置", "Settings" },
                    EditorStyles.toolbarButton, GUILayout.Width(160f)) == 1;
                var asset = (InputBindingAsset)EditorGUILayout.ObjectField(_asset, typeof(InputBindingAsset), false, GUILayout.MinWidth(180f));
                if (asset != _asset) { SetAsset(asset); GUIUtility.ExitGUI(); }
                if (GUILayout.Button("新建绑定集", EditorStyles.toolbarButton, GUILayout.Width(90f))) CreateBindingAsset();
                if (GUILayout.Button("刷新", EditorStyles.toolbarButton, GUILayout.Width(50f))) RequestRefresh();
                using (new EditorGUI.DisabledScope(!_showSettings && _asset == null))
                    if (GUILayout.Button(_showSettings ? "保存设置" : "保存", EditorStyles.toolbarButton, GUILayout.Width(70f)))
                    {
                        if (_showSettings) SaveSettings();
                        else Save();
                    }
            }
        }

        private void DrawSettings()
        {
            var settings = ActionInputEditorSettings.instance;
            _settingsScroll = EditorGUILayout.BeginScrollView(_settingsScroll);
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            using (var serialized = new SerializedObject(settings))
            {
                serialized.Update();
                EditorGUILayout.LabelField("共享系统配置", _titleStyle);
                EditorGUILayout.PropertyField(serialized.FindProperty("_systemConfig"), new GUIContent("ActionSystem 配置"));
                EditorGUILayout.HelpBox("Action／RouteSet 默认读取此配置的输入集；运行时 Host 也应引用同一份配置。单资产覆盖只筛选编辑选项，不切换运行时输入。", MessageType.Info);
                EditorGUILayout.Space();
                EditorGUILayout.LabelField("输入资产目录", _titleStyle);
                DrawDirectorySetting(serialized.FindProperty("_configurationRoot"), "所有输入配置根目录");
                EditorGUILayout.PropertyField(serialized.FindProperty("_definitionSubdirectory"), new GUIContent("定义子目录（相对绑定集）"));
                DrawDirectorySetting(serialized.FindProperty("_generatedCodeRoot"), "新绑定集代码输出根目录");
                if (serialized.ApplyModifiedProperties()) InputEditorContext.SettingsChanged();
                DrawSystemConfig(settings);
                string error = settings.GetError();
                if (!string.IsNullOrEmpty(error)) EditorGUILayout.HelpBox(error, MessageType.Error);
                EditorGUILayout.HelpBox("新建绑定集只需输入名称，自动建立同名文件夹与定义子目录。“纳入已有”只检索配置根目录内的定义，并按实际所属绑定集分类。", MessageType.Info);
                EditorGUILayout.LabelField("新建示例", EditorStyles.boldLabel);
                EditorGUILayout.LabelField(settings.ConfigurationRoot + "/PlayerInputs/PlayerInputs.asset", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.LabelField(settings.ConfigurationRoot + "/PlayerInputs/" + settings.DefinitionSubdirectory + "/Move.asset", EditorStyles.wordWrappedMiniLabel);
                EditorGUILayout.HelpBox("代码输出根目录只作为新绑定集的生成路径默认值；是否生成代码仍由绑定集决定。修改设置不会搬动已有资产、覆盖已有生成路径或重写原生输入源。", MessageType.None);
                if (_asset != null)
                {
                    try { EditorGUILayout.LabelField("当前绑定集的新定义目录", settings.GetDefinitionDirectory(_asset), EditorStyles.wordWrappedMiniLabel); }
                    catch (InvalidOperationException errorInfo) { EditorGUILayout.HelpBox(errorInfo.Message, MessageType.Warning); }
                }
                if (GUILayout.Button("保存设置", GUILayout.Width(120f))) SaveSettings();
                if (!string.IsNullOrEmpty(_status)) EditorGUILayout.LabelField(_status, EditorStyles.wordWrappedMiniLabel);
            }
            EditorGUILayout.EndScrollView();
        }

        private void DrawSystemConfig(ActionInputEditorSettings settings)
        {
            EditorGUILayout.Space();
            if (settings.SystemConfig != null)
            {
                using (var serialized = new SerializedObject(settings.SystemConfig))
                {
                    serialized.Update();
                    EditorGUILayout.PropertyField(serialized.FindProperty("_defaultInputBindings"),
                        new GUIContent("系统默认输入集", "直接编辑共享 SO；Host 下次初始化时读取此值。"));
                    if (serialized.ApplyModifiedProperties()) InputEditorContext.SettingsChanged();
                }
                EditorGUILayout.LabelField("配置来源", AssetDatabase.GetAssetPath(settings.SystemConfig), EditorStyles.wordWrappedMiniLabel);
            }
            else EditorGUILayout.HelpBox("请选择或创建系统配置；默认输入集不再单独保存在编辑器设置中。", MessageType.Info);
            if (settings.HasLegacyDefault)
                EditorGUILayout.HelpBox("检测到旧默认输入引用。保存设置时会迁入系统配置；目标已有不同值时会保留双方并提示。单资产覆盖表不参与迁移。", MessageType.Warning);
            if (GUILayout.Button(settings.HasLegacyDefault ? "创建系统配置并迁移旧默认" : "创建系统配置", GUILayout.Width(230f)))
            {
                try
                {
                    var config = settings.CreateSystemConfig();
                    InputEditorContext.SettingsChanged();
                    _status = "系统配置已创建：" + AssetDatabase.GetAssetPath(config) + "；运行时 Host 请引用同一份配置。";
                }
                catch (Exception error) { _status = error.Message; }
            }
        }

        private void DrawDirectorySetting(SerializedProperty property, string label)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PropertyField(property, new GUIContent(label));
                if (GUILayout.Button("选择", GUILayout.Width(48f)))
                {
                    string initial = AssetDatabase.IsValidFolder(property.stringValue) ? Path.GetFullPath(property.stringValue) : Application.dataPath;
                    string selected = EditorUtility.OpenFolderPanel(label, initial, string.Empty);
                    if (!string.IsNullOrEmpty(selected))
                    {
                        string relative = FileUtil.GetProjectRelativePath(selected).Replace('\\', '/');
                        if (relative == "Assets" || relative.StartsWith("Assets/", StringComparison.Ordinal)) property.stringValue = relative;
                        else _status = "请选择当前项目 Assets 内的目录；也可以直接填写尚未创建的 Assets 路径。";
                    }
                }
            }
        }

        private void SaveSettings()
        {
            var settings = ActionInputEditorSettings.instance;
            string error = settings.GetError();
            if (error != null) { _status = error; return; }
            try
            {
                settings.MigrateLegacyDefault();
                settings.SaveSettings();
                if (settings.SystemConfig != null) AssetDatabase.SaveAssetIfDirty(settings.SystemConfig);
                InputEditorContext.SettingsChanged();
                _status = "输入编辑设置与共享系统配置已保存；单资产覆盖保留，现有资产未移动。";
            }
            catch (Exception failure) { _status = failure.Message; }
        }

        private void DrawSource()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                using (new EditorGUILayout.HorizontalScope())
                {
                    EditorGUILayout.LabelField(_asset.name + (EditorUtility.IsDirty(_asset) ? " *" : ""), _titleStyle);
                    GUILayout.Label($"{_asset.Bindings.Count} 项  /  {_validation.ErrorCount} 错误  /  {_validation.WarningCount} 提示", EditorStyles.miniLabel, GUILayout.Width(225f));
                }
                _serialized.Update();
                EditorGUILayout.PropertyField(_serialized.FindProperty("_sourceAsset"), new GUIContent("源 InputAction 资产"));
                if (_serialized.ApplyModifiedProperties()) RequestRefresh();
                using (new EditorGUILayout.HorizontalScope())
                {
                    GUILayout.Label("键位与交互由源资产配置；此处只维护输入映射。", _subtitleStyle);
                    using (new EditorGUI.DisabledScope(_asset.EditorSourceAsset == null))
                        if (GUILayout.Button("打开原输入资产", GUILayout.Width(125f))) AssetDatabase.OpenAsset(_asset.EditorSourceAsset);
                }
                foreach (string error in _validation.Errors) EditorGUILayout.HelpBox(error, MessageType.Error);
            }
        }

        private void DrawList()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox, GUILayout.Width(270f)))
            {
                _search = EditorGUILayout.TextField(_search, EditorStyles.toolbarSearchField);
                using (new EditorGUILayout.HorizontalScope())
                {
                    if (GUILayout.Button("新建定义")) CreateDefinition();
                    if (GUILayout.Button("纳入已有")) ShowDefinitions(GUILayoutUtility.GetLastRect());
                }
                _listScroll = EditorGUILayout.BeginScrollView(_listScroll);
                for (int i = 0; i < _asset.Bindings.Count; i++)
                {
                    var binding = _asset.Bindings[i];
                    string name = DefinitionName(binding?.Definition);
                    if (!string.IsNullOrEmpty(_search) &&
                        (name + " " + binding?.CodeName).IndexOf(_search, StringComparison.OrdinalIgnoreCase) < 0) continue;
                    var rect = EditorGUILayout.GetControlRect(false, 45f);
                    if (binding?.EntryId == _selectedId)
                        EditorGUI.DrawRect(rect, EditorGUIUtility.isProSkin ? new Color(0.22f, 0.36f, 0.49f) : new Color(0.72f, 0.84f, 0.94f));
                    if (GUI.Button(rect, GUIContent.none, GUIStyle.none))
                    {
                        _selectedId = binding?.EntryId;
                        GUI.FocusControl(null);
                    }
                    GUI.Label(new Rect(rect.x + 6f, rect.y + 3f, rect.width - 75f, 20f), name, EditorStyles.boldLabel);
                    GUI.Label(new Rect(rect.x + 6f, rect.y + 25f, rect.width - 12f, 17f), binding?.CodeName ?? "空条目", EditorStyles.miniLabel);
                    string state = _validation.Entries[i].Errors.Count > 0 ? "待修正" : "可用";
                    GUI.Label(new Rect(rect.xMax - 64f, rect.y + 5f, 62f, 20f), state, EditorStyles.miniLabel);
                }
                EditorGUILayout.EndScrollView();
                int selected = FindSelectedIndex();
                using (new EditorGUILayout.HorizontalScope())
                {
                    using (new EditorGUI.DisabledScope(selected <= 0))
                        if (GUILayout.Button("上移")) Move(selected, -1);
                    using (new EditorGUI.DisabledScope(selected < 0 || selected >= _asset.Bindings.Count - 1))
                        if (GUILayout.Button("下移")) Move(selected, 1);
                    using (new EditorGUI.DisabledScope(selected < 0))
                        if (GUILayout.Button("移除绑定")) Remove(selected);
                }
            }
        }

        private void DrawDetails()
        {
            using (new EditorGUILayout.VerticalScope(GUILayout.ExpandWidth(true)))
            {
                _detailScroll = EditorGUILayout.BeginScrollView(_detailScroll);
                int index = FindSelectedIndex();
                if (index < 0) EditorGUILayout.HelpBox("新建或选择左侧输入项。", MessageType.Info);
                else
                {
                    _serialized.Update();
                    var row = _serialized.FindProperty("_bindings").GetArrayElementAtIndex(index);
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        EditorGUILayout.LabelField("输入定义", EditorStyles.boldLabel);
                        EditorGUILayout.PropertyField(row.FindPropertyRelative("_definition"), new GUIContent("定义资产"));
                        EditorGUILayout.PropertyField(row.FindPropertyRelative("_codeName"), new GUIContent("代码名称"));
                        if (_serialized.ApplyModifiedProperties()) RequestRefresh();
                        DrawDefinition(row.FindPropertyRelative("_definition").objectReferenceValue as InputDefinition);
                        EditorGUILayout.LabelField("条目标识", _asset.Bindings[index]?.EntryId ?? "未分配", EditorStyles.miniLabel);
                    }
                    using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
                    {
                        EditorGUILayout.LabelField("设备输入映射", EditorStyles.boldLabel);
                        DrawActionField("普通 Action", row.FindPropertyRelative("_action").objectReferenceValue as InputActionReference, false);
                        DrawActionField("长按 Action", row.FindPropertyRelative("_holdAction").objectReferenceValue as InputActionReference, true);
                        EditorGUILayout.HelpBox("IsPressed 表示当前按住；Held 只在绑定的 Hold Interaction 达到阈值时触发。未配置长按 Action 就不产生 Held。", MessageType.None);
                        var entry = _validation.Entries[index];
                        EditorGUILayout.LabelField("可用阶段", InputBindingValidation.PhaseLabel(entry.Capabilities.SupportedPhases), EditorStyles.wordWrappedLabel);
                        foreach (string error in entry.Errors) EditorGUILayout.HelpBox(error, MessageType.Error);
                        foreach (string warning in entry.Warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
                    }
                }
                DrawExtensionEvents();
                DrawGenerationSettings();
                EditorGUILayout.EndScrollView();
            }
        }

        private void DrawDefinition(InputDefinition definition)
        {
            if (definition == null) return;
            using (var serialized = new SerializedObject(definition))
            {
                serialized.Update();
                EditorGUILayout.PropertyField(serialized.FindProperty("_semanticName"), new GUIContent("显示名称"));
                EditorGUILayout.PropertyField(serialized.FindProperty("_valueKind"), new GUIContent("数值类型"));
                if (serialized.ApplyModifiedProperties())
                {
                    if (!_editedDefinitions.Contains(definition)) _editedDefinitions.Add(definition);
                    RequestRefresh();
                }
            }
            if (GUILayout.Button("在 Project 中定位定义", EditorStyles.miniButton)) EditorGUIUtility.PingObject(definition);
        }

        private void DrawActionField(string label, InputActionReference reference, bool hold)
        {
            using (new EditorGUILayout.HorizontalScope())
            {
                EditorGUILayout.PrefixLabel(label);
                using (new EditorGUI.DisabledScope(_asset.EditorSourceAsset == null || FindSelectedIndex() < 0))
                    if (GUILayout.Button(reference != null && reference.action != null ? reference.action.actionMap.name + "/" + reference.action.name : "<无 / 未绑定>", EditorStyles.popup))
                        ShowActions(GUILayoutUtility.GetLastRect(), reference, hold);
                using (new EditorGUI.DisabledScope(reference == null))
                    if (GUILayout.Button("清除", EditorStyles.miniButton, GUILayout.Width(44f))) AssignAction(_asset, _selectedId, hold, null);
            }
        }

        private void DrawExtensionEvents()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                EditorGUILayout.LabelField("扩展事件访问", EditorStyles.boldLabel);
                EditorGUILayout.HelpBox("项目扩展共用的事件引用；不绑定设备、不自动触发。与输入一起生成访问代码，无需逐角色拖引用。", MessageType.None);
                _serialized.Update();
                EditorGUILayout.PropertyField(_serialized.FindProperty("_events"), new GUIContent("事件映射"), true);
                if (_serialized.ApplyModifiedProperties())
                {
                    if (_asset.EnsureEntryIds()) EditorUtility.SetDirty(_asset);
                    RequestRefresh();
                }
                foreach (string warning in _validation.Warnings) EditorGUILayout.HelpBox(warning, MessageType.Warning);
            }
        }

        private void DrawGenerationSettings()
        {
            using (new EditorGUILayout.VerticalScope(EditorStyles.helpBox))
            {
                _showGeneration = EditorGUILayout.Foldout(_showGeneration, "代码访问设置", true);
                if (!_showGeneration) return;
                _serialized.Update();
                var enabled = _serialized.FindProperty("_generateAccessClass");
                EditorGUILayout.PropertyField(enabled, new GUIContent("生成访问类"));
                using (new EditorGUI.DisabledScope(!enabled.boolValue))
                {
                    EditorGUILayout.PropertyField(_serialized.FindProperty("_generatedClassName"), new GUIContent("类名"));
                    EditorGUILayout.PropertyField(_serialized.FindProperty("_generatedNamespace"), new GUIContent("命名空间"));
                    EditorGUILayout.PropertyField(_serialized.FindProperty("_generatedFilePath"), new GUIContent("输出路径"));
                }
                if (_serialized.ApplyModifiedProperties()) RequestRefresh();
                if (!_asset.GenerateAccessClass)
                {
                    EditorGUILayout.HelpBox("生成访问类为可选功能；关闭后保留已有文件，输入路由仍可直接引用定义资产。", MessageType.None);
                    return;
                }
                EditorGUILayout.HelpBox("保存时更新输入／扩展事件访问代码。重命名保留旧别名；移除保留失效成员和 TryGet 查询，缺失依赖的扩展应停止启用。历史名字不可复用于另一输入；生成类名／命名空间更改仍需同步调用方。", MessageType.None);
                if (!string.IsNullOrEmpty(_generationError)) EditorGUILayout.HelpBox(_generationError, MessageType.Error);
                if (!string.IsNullOrEmpty(_generationResult))
                    EditorGUILayout.HelpBox(_generationResult, _generationFailed ? MessageType.Error : MessageType.Info);
                if (GUILayout.Button("保存并重新生成")) Save();
                _showGenerationPreview = EditorGUILayout.Foldout(_showGenerationPreview, "生成代码预览", true);
                if (_showGenerationPreview && _generationPreview != null)
                {
                    _generationScroll = EditorGUILayout.BeginScrollView(_generationScroll, GUILayout.Height(220f));
                    EditorGUILayout.SelectableLabel(_generationPreview, EditorStyles.textArea,
                        GUILayout.MinWidth(500f), GUILayout.Height(_generationPreviewHeight));
                    EditorGUILayout.EndScrollView();
                }
            }
        }

        private void ShowActions(Rect rect, InputActionReference selected, bool hold)
        {
            var owner = _asset;
            string entryId = _selectedId;
            var definition = owner.Bindings[FindSelectedIndex()]?.Definition;
            var all = new List<SelectionPopupItem> { new("<无 / 未绑定>", null) };
            var maps = new Dictionary<string, List<SelectionPopupItem>>();
            foreach (var option in _actionOptions)
            {
                var candidate = new InputActionBinding(definition, hold ? null : option.Reference, hold ? option.Reference : null);
                var capability = InputBindingCapabilities.Analyze(owner, candidate);
                bool supported = capability.Supports(hold ? InputPhase.Held : InputPhase.Started);
                var item = new SelectionPopupItem(option.Map + "/" + option.Name, option.Reference,
                    option.Summary, supported ? "可绑定" : "不兼容", isDisabled: !supported,
                    tooltip: string.Join("\n", capability.Errors));
                all.Add(item);
                if (!maps.TryGetValue(option.Map, out var items)) maps.Add(option.Map, items = new List<SelectionPopupItem>());
                items.Add(item);
            }
            var pages = new List<SelectionPopupPage> { new("全部", all) };
            foreach (var map in maps) pages.Add(new SelectionPopupPage(map.Key, map.Value));
            if (_actionOptions.Count == 0) _status = "没有可选的持久 Action 引用，请确认源资产为已导入的 .inputactions。";
            PopupWindow.Show(rect, new SelectionPopup(pages,
                item => AssignAction(owner, entryId, hold, item.Value as InputActionReference), selected));
        }

        private void AssignAction(InputBindingAsset owner, string entryId, bool hold, InputActionReference reference)
        {
            if (owner == null || owner != _asset) return;
            using (var serialized = new SerializedObject(owner))
            {
                var rows = serialized.FindProperty("_bindings");
                for (int i = 0; i < rows.arraySize; i++)
                {
                    var row = rows.GetArrayElementAtIndex(i);
                    if (row.FindPropertyRelative("_entryId").stringValue != entryId) continue;
                    row.FindPropertyRelative(hold ? "_holdAction" : "_action").objectReferenceValue = reference;
                    serialized.ApplyModifiedProperties();
                    break;
                }
            }
            RequestRefresh();
        }

        private void ShowDefinitions(Rect rect)
        {
            var owner = _asset;
            string root = ActionInputEditorSettings.instance.ConfigurationRoot;
            var pages = InputDefinitionCatalog.BuildPages(root, owner);
            _status = $"纳入范围：{root}。按实际绑定引用分类；共享定义可在多个绑定集页签中出现。";
            PopupWindow.Show(rect, new SelectionPopup(pages, item =>
            {
                if (_asset == owner) AddDefinition(item.Value as InputDefinition);
            }));
        }

        private void AddDefinition(InputDefinition definition)
        {
            if (definition == null) return;
            foreach (var binding in _asset.Bindings)
                if (binding?.Definition == definition) { _selectedId = binding.EntryId; return; }
            _serialized.Update();
            var rows = _serialized.FindProperty("_bindings");
            int index = rows.arraySize;
            rows.InsertArrayElementAtIndex(index);
            var row = rows.GetArrayElementAtIndex(index);
            _selectedId = Guid.NewGuid().ToString("N");
            row.FindPropertyRelative("_entryId").stringValue = _selectedId;
            row.FindPropertyRelative("_codeName").stringValue = InputBindingValidation.SuggestCodeName(definition.name);
            row.FindPropertyRelative("_definition").objectReferenceValue = definition;
            row.FindPropertyRelative("_action").objectReferenceValue = null;
            row.FindPropertyRelative("_holdAction").objectReferenceValue = null;
            _serialized.ApplyModifiedProperties();
            RequestRefresh();
        }

        private void CreateDefinition()
        {
            var owner = _asset;
            var settings = ActionInputEditorSettings.instance;
            string directory;
            try { directory = settings.GetDefinitionDirectory(owner); }
            catch (InvalidOperationException error) { _status = error.Message; return; }
            PopupWindow.Show(GUILayoutUtility.GetLastRect(), new InputAssetNamePopup("新建输入定义", "Input",
                name => directory + "/" + name + ".asset", name =>
                {
                    if (_asset != owner) throw new InvalidOperationException("当前绑定集已切换，请重新新建定义。");
                    string path = directory + "/" + name + ".asset";
                    if (File.Exists(path) || AssetDatabase.LoadMainAssetAtPath(path) != null)
                        throw new IOException("该名称已有资产，请换一个名称。");
                    ActionInputEditorSettings.EnsureDirectory(directory);
                    var definition = CreateInstance<InputDefinition>();
                    definition.name = name;
                    using (var serialized = new SerializedObject(definition))
                    {
                        serialized.FindProperty("_semanticName").stringValue = name;
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                    AssetDatabase.CreateAsset(definition, path);
                    AddDefinition(definition);
                    _status = "已创建 " + path + "；撤销登记会保留定义资产。";
                    Repaint();
                }));
        }

        private void CreateBindingAsset()
        {
            var settings = ActionInputEditorSettings.instance;
            PopupWindow.Show(GUILayoutUtility.GetLastRect(), new InputAssetNamePopup("新建输入绑定集", "InputBindings",
                name => settings.ConfigurationRoot + "/" + name + "/" + name + ".asset", name =>
                {
                    string error = settings.GetError();
                    if (error != null) throw new InvalidOperationException(error);
                    string directory = settings.ConfigurationRoot + "/" + name;
                    if (Directory.Exists(directory) || File.Exists(directory) || AssetDatabase.IsValidFolder(directory))
                        throw new IOException("已有同名目录，请换一个绑定集名称；已有绑定集可直接打开。");
                    ActionInputEditorSettings.EnsureDirectory(directory + "/" + settings.DefinitionSubdirectory);
                    var asset = CreateInstance<InputBindingAsset>();
                    asset.name = name;
                    using (var serialized = new SerializedObject(asset))
                    {
                        string className = InputBindingValidation.SuggestCodeName(name) + "Access";
                        serialized.FindProperty("_generatedClassName").stringValue = className;
                        serialized.FindProperty("_generatedFilePath").stringValue = settings.GeneratedCodeRoot + "/" + name + "/" + className + ".cs";
                        serialized.ApplyModifiedPropertiesWithoutUndo();
                    }
                    AssetDatabase.CreateAsset(asset, directory + "/" + name + ".asset");
                    SetAsset(asset);
                    _status = "已创建同名目录、输入绑定集与定义子目录。";
                    EditorGUIUtility.PingObject(asset);
                }));
        }

        private void Move(int index, int offset)
        {
            _serialized.Update();
            _serialized.FindProperty("_bindings").MoveArrayElement(index, index + offset);
            _serialized.ApplyModifiedProperties();
            RequestRefresh();
            GUIUtility.ExitGUI();
        }

        private void Remove(int index)
        {
            _serialized.Update();
            _serialized.FindProperty("_bindings").DeleteArrayElementAtIndex(index);
            _serialized.ApplyModifiedProperties();
            _selectedId = null;
            RequestRefresh();
            GUIUtility.ExitGUI();
        }

        private void Save()
        {
            _serialized.ApplyModifiedProperties();
            Undo.RecordObject(_asset, "补齐输入条目标识");
            if (_asset.EnsureEntryIds()) EditorUtility.SetDirty(_asset);
            AssetDatabase.SaveAssetIfDirty(_asset);
            int count = 0;
            foreach (var definition in _editedDefinitions)
                if (definition != null) { AssetDatabase.SaveAssetIfDirty(definition); count++; }
            _editedDefinitions.Clear();
            InputEditorContext.Invalidate(_asset);
            Refresh();
            _status = $"已保存绑定集及 {count} 份本窗口编辑的定义；{_validation.ErrorCount} 项错误可继续作为草稿修正。";
            _generationResult = null;
            if (_asset.GenerateAccessClass)
            {
                _generationFailed = !InputAccessCodeGenerator.TryGenerate(_asset, out _generationResult);
                _status += _generationFailed ? " 代码生成失败，详见代码访问设置。" : " " + _generationResult;
                if (_generationFailed) _showGeneration = true;
            }
            GUIUtility.ExitGUI();
        }

        private int FindSelectedIndex()
        {
            if (_asset == null || string.IsNullOrEmpty(_selectedId)) return -1;
            for (int i = 0; i < _asset.Bindings.Count; i++)
                if (_asset.Bindings[i]?.EntryId == _selectedId) return i;
            return -1;
        }

        private static string DefinitionName(InputDefinition definition) => definition == null ? "<缺少定义>" :
            string.IsNullOrWhiteSpace(definition.SemanticName) ? definition.name : definition.SemanticName;
    }
}
