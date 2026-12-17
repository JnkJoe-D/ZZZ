using UnityEngine;
using UnityEditor;

namespace ATEditor.Editor
{
    /// <summary>
    /// 工具栏视图
    /// </summary>
    public class ToolbarView
    {
        private ATEditorWindow window;
        private ATEditorState state;
        private ATEditorEvents events;

        // 缓存圆角按钮样式（懒初始化）
        private static GUIStyle _roundedButtonStyle;
        private static GUIStyle _roundedToggleStyle;

        private static GUIStyle RoundedButtonStyle
        {
            get
            {
                if (_roundedButtonStyle == null)
                {
                    _roundedButtonStyle = new GUIStyle("miniButton")
                    {
                        fontSize = 11,
                        fixedHeight = 16,
                        padding = new RectOffset(6, 6, 1, 1),
                        margin = new RectOffset(2, 2, 1, 0),
                        alignment = TextAnchor.MiddleCenter,
                    };
                }
                return _roundedButtonStyle;
            }
        }

        private static GUIStyle RoundedToggleStyle
        {
            get
            {
                if (_roundedToggleStyle == null)
                {
                    _roundedToggleStyle = new GUIStyle("miniButton")
                    {
                        fontSize = 11,
                        fixedHeight = 16,
                        padding = new RectOffset(6, 6, 1, 1),
                        margin = new RectOffset(2, 2, 1, 0),
                        alignment = TextAnchor.MiddleCenter,
                    };
                }
                return _roundedToggleStyle;
            }
        }

        public ToolbarView(ATEditorWindow window, ATEditorState state, ATEditorEvents events)
        {
            this.window = window;
            this.state = state;
            this.events = events;
        }

        public void DoGUI()
        {
            EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
            
            GUILayout.Space(8);
            
            // 播放控制组（保持原有 toolbarButton 样式）
            DrawTransportControls();
            
            GUILayout.Space(4);

            // 归一化文件操作下拉菜单（左边界紧挨播放栏右边界）
            DrawFileMenuDropdown();

            GUILayout.Space(6);

            // 角色工作区选择器
            DrawWorkspaceSelector();

            // 弹性留白，使资产标题居中
            GUILayout.FlexibleSpace();

            // 视口控制 (中间居中) - 资产名称按钮（无边框，文字加粗，动态宽度，带 hover 与选中反馈）
            DrawAssetTitleButton();

            // 弹性留白
            GUILayout.FlexibleSpace();

            // 缩放复原按钮保持原有样式（用户要求不改圆角）
            if (GUILayout.Button($"{Lan.Zoom}: {state.zoom:F0}px/s", EditorStyles.toolbarButton, GUILayout.Width(100)))
            {
                state.ResetView();
                events.OnRepaintRequest?.Invoke();
            }

            GUILayout.Space(4);
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>
        /// 绘制居中无边框加粗资产名称按钮（动态宽度，支持 Hover 和选中状态反馈）
        /// </summary>
        private void DrawAssetTitleButton()
        {
            string displayName;
            if (state.currentTimeline == null)
            {
                displayName = "未打开动作";
            }
            else
            {
                displayName = string.IsNullOrEmpty(state.currentFilePath) 
                    ? (string.IsNullOrEmpty(state.currentTimeline.name) ? "未保存" : state.currentTimeline.name) 
                    : System.IO.Path.GetFileName(state.currentFilePath);
            }

            GUIContent content = new GUIContent(displayName);
            GUIStyle labelStyle = new GUIStyle(EditorStyles.boldLabel)
            {
                fontSize = 12,
                alignment = TextAnchor.MiddleCenter,
                padding = new RectOffset(10, 10, 0, 0)
            };

            Vector2 textSize = labelStyle.CalcSize(content);
            float btnWidth = Mathf.Max(80f, textSize.x + 20f);
            float btnHeight = 20f;

            Rect rect = GUILayoutUtility.GetRect(btnWidth, btnHeight, GUILayout.ExpandWidth(false));

            bool isHover = rect.Contains(Event.current.mousePosition);
            bool isSelected = state.isTimelineSelected;

            // 绘制底色反馈（无边框）：
            // 选中状态：深蓝胶囊高亮底色
            // Hover 状态：微弱提亮底色
            // 默认状态：完全无边框透明
            if (isSelected)
            {
                EditorGUI.DrawRect(rect, new Color(0.22f, 0.42f, 0.68f, 0.95f));
            }
            else if (isHover)
            {
                EditorGUI.DrawRect(rect, new Color(0.28f, 0.28f, 0.28f, 0.75f));
            }

            // 绘制加粗文字
            labelStyle.normal.textColor = isSelected ? Color.white : (isHover ? Color.white : new Color(0.85f, 0.85f, 0.85f, 0.95f));
            GUI.Label(rect, content, labelStyle);

            // 处理点击事件
            if (Event.current.type == EventType.MouseDown && rect.Contains(Event.current.mousePosition) && Event.current.button == 0)
            {
                window.SelectTimeline();
                Event.current.Use();
            }
        }

        /// <summary>
        /// 绘制归一化文件菜单下拉按钮（包含：导入、导出/另存、保存、关闭、设置）
        /// </summary>
        private void DrawFileMenuDropdown()
        {
            var oldBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.92f, 0.92f, 0.92f, 1f);
            if (EditorGUILayout.DropdownButton(new GUIContent("文件"), FocusType.Passive, EditorStyles.toolbarDropDown, GUILayout.Width(56)))
            {
                GenericMenu menu = new GenericMenu();
                menu.AddItem(new GUIContent("导入..."), false, OnImport);
                menu.AddItem(new GUIContent("导出/导出本地"), false, OnExportDual);
                var sync = new GUIContent("导出/同步到服务端");
                if (state.currentTimeline != null && !string.IsNullOrEmpty(state.currentFilePath))
                    menu.AddItem(sync, false, () => TimelineSyncWindow.SyncCurrent(window));
                else menu.AddDisabledItem(sync);
                menu.AddItem(new GUIContent("同步面板"), false, () => TimelineSyncWindow.Open(window));
                menu.AddItem(new GUIContent(Lan.Save), false, OnSaveDual);
                menu.AddSeparator("");
                menu.AddItem(new GUIContent("关闭"), false, OnClose);
                menu.AddSeparator("");
                menu.AddItem(new GUIContent(Lan.Settings + "..."), false, OnSettings);
                menu.ShowAsContext();
            }
            GUI.backgroundColor = oldBg;
        }

        #region 按钮回调

        private void OnJumpToStart()
        {
            if (!CheckTarget()) return;
            window.JumpToStart();
            events.OnRepaintRequest?.Invoke();
        }

        private void OnPrevFrame()
        {
            if (!CheckTarget()) return;
            window.StepBackward();
            events.OnRepaintRequest?.Invoke();
        }

        private void OnNextFrame()
        {
            if (!CheckTarget()) return;
            window.StepForward();
            events.OnRepaintRequest?.Invoke();
        }

        private void OnJumpToEnd()
        {
            if (!CheckTarget()) return;
            window.JumpToEnd();
            events.OnRepaintRequest?.Invoke();
        }

        /// <summary>
        /// 绘制播放控制按钮（保持原有紧凑 toolbarButton 样式）
        /// </summary>
        private void DrawTransportControls()
        {
            // 跳转首帧
            if (GUILayout.Button(EditorGUIUtility.IconContent("d_Animation.FirstKey"), EditorStyles.toolbarButton, GUILayout.Width(30)))
            {
                OnJumpToStart();
            }

            // 上一帧
            if (GUILayout.Button(EditorGUIUtility.IconContent("d_Animation.PrevKey"), EditorStyles.toolbarButton, GUILayout.Width(30)))
            {
                OnPrevFrame();
            }
            // 播放/暂停
            var icon = window.IsPlaying ? EditorGUIUtility.IconContent("d_PauseButton") : EditorGUIUtility.IconContent("d_PlayButton");
            string tooltip = window.IsPlaying ? Lan.Pause : Lan.Play;
            if (GUILayout.Button(new GUIContent(icon.image, tooltip), EditorStyles.toolbarButton, GUILayout.Width(35)))
            {
                OnTogglePlay();
            }

            // 停止
            if (GUILayout.Button(new GUIContent(EditorGUIUtility.IconContent("d_PreMatQuad").image, Lan.StopTooltip), EditorStyles.toolbarButton, GUILayout.Width(35)))
            {
                OnStop();
            }
            // 下一帧
            if (GUILayout.Button(EditorGUIUtility.IconContent("d_Animation.NextKey"), EditorStyles.toolbarButton, GUILayout.Width(30)))
            {
                OnNextFrame();
            }

            // 跳转末帧
            if (GUILayout.Button(EditorGUIUtility.IconContent("d_Animation.LastKey"), EditorStyles.toolbarButton, GUILayout.Width(30)))
            {
                OnJumpToEnd();
            }
        }

        private void OnTogglePlay()
        {
            if (!CheckTarget()) return;
            window.TogglePlay();
        }

        private void OnStop()
        {
            window.Stop();
            events.OnRepaintRequest?.Invoke();
        }

        private void OnImport()
        {
            ImportTimelineWindow.Show(window.OpenTimeline, state.currentFilePath);
        }

        private void OnClose()
        {
            window.CloseCurrentTimeline();
        }

        public void OpenImportDialog()
        {
            OnImport();
        }

        /// <summary>
        /// 纯粹导出动作副本到指定文件（不切换工作区、不改变当前编辑文件引用、不改变当前动作名称）
        /// </summary>
        private void OnExportDual()
        {
            var database = ATEditorWorkspaceDatabase.Instance;
            var workspace = string.IsNullOrEmpty(state.currentFilePath) ? state.ActiveWorkspace :
                database.GetWorkspaceByAssetPath(state.currentFilePath);
            if (workspace?.SaveSoOnly == true)
            {
                if (!SelectDestination("导出 JSON 副本", false, out var path)) return;
                try
                {
                    TimelineAuthoring.ExportJson(state.currentTimeline, path);
                    EditorUtility.DisplayDialog("导出完成", path, "确定");
                }
                catch (System.Exception error)
                {
                    EditorUtility.DisplayDialog("导出失败", error.Message, "确定");
                }
                return;
            }
            if (ExportDualDirect(out string selectedJsonDir, out string targetAssetDir, out string fileName))
            {
                EditorUtility.DisplayDialog("导出完成", $"动作已成功导出副本：\nJSON: {selectedJsonDir}/{fileName}.json\nSO: {targetAssetDir}/{fileName}.asset\n\n当前编辑器继续保持编辑原有动作。", "确定");
            }
        }

        /// <summary>
        /// 执行直接导出，返回是否成功导出文件
        /// </summary>
        public bool ExportDualDirect(out string selectedJsonDir, out string targetAssetDir, out string fileName)
        {
            selectedJsonDir = string.Empty;
            targetAssetDir = string.Empty;
            fileName = string.Empty;

            if (state.currentTimeline == null) return false;
            
            if (!SelectDestination("导出动作副本", false, out var path)) return false;
            var database = ATEditorWorkspaceDatabase.Instance;
            var workspace = database.GetWorkspaceByAssetPath(path) ?? state.ActiveWorkspace;
            if (!TrySave(workspace, path, true, out var result)) return false;
            selectedJsonDir = System.IO.Path.GetDirectoryName(result.Json);
            targetAssetDir = System.IO.Path.GetDirectoryName(result.So);
            fileName = System.IO.Path.GetFileNameWithoutExtension(result.So);
            return true;
        }

        public bool SaveCurrentTimeline()
        {
            if (state.currentTimeline == null) return false;
            string path = state.currentFilePath;
            var database = ATEditorWorkspaceDatabase.Instance;
            var workspace = string.IsNullOrEmpty(path) ? state.ActiveWorkspace : database.GetWorkspaceByAssetPath(path);
            if (string.IsNullOrEmpty(path) && !SelectDestination("保存动作", workspace?.SaveSoOnly == true, out path))
                return false;
            workspace = database.GetWorkspaceByAssetPath(path) ?? workspace;
            // 未归属 SO 原地保存，避免按上一次工作区生成错误的 JSON 副本。
            bool? exportJson = workspace == null && path.EndsWith(".asset", System.StringComparison.OrdinalIgnoreCase)
                ? false : (bool?)null;
            if (!TrySave(workspace, path, exportJson, out var result)) return false;
            state.currentTimeline.name = System.IO.Path.GetFileNameWithoutExtension(result.So);
            state.currentFilePath = result.So;
            return true;
        }

        private void OnSaveDual() => SaveCurrentTimeline();

        private bool SelectDestination(string title, bool soOnly, out string path)
        {
            string directory = soOnly ? state.GetActiveWorkspaceAssetDirectory() : state.GetActiveWorkspaceJsonDirectory();
            string name = string.IsNullOrEmpty(state.currentTimeline.name) ? "未命名" : state.currentTimeline.name;
            string start = System.IO.Directory.Exists(directory) ? System.IO.Path.GetFullPath(directory) : Application.dataPath;
            path = EditorUtility.SaveFilePanel(title, start, name, soOnly ? "asset" : "json");
            return !string.IsNullOrEmpty(path);
        }

        private bool TrySave(ATWorkspaceDefinition workspace, string path, bool? exportJson, out (string So, string Json) result)
        {
            result = default;
            try
            {
                result = TimelineAuthoring.Save(state.currentTimeline, workspace, path, exportJson);
                return true;
            }
            catch (System.Exception error)
            {
                EditorUtility.DisplayDialog("保存时间轴失败", error.Message, "确定");
                return false;
            }
        }

        private void OnSettings()
        {
            ATEditorSettingsWindow.Show(state, () => {
                events.OnRepaintRequest?.Invoke();
            });
        }

        /// <summary>
        /// 绘制角色工作区选择器下拉框
        /// </summary>
        private void DrawWorkspaceSelector()
        {
            var ws = state.ActiveWorkspace;
            string display = ws != null ? $"{ws.Category} / {ws.DisplayName}" : "选择工作区";

            var oldBg = GUI.backgroundColor;
            GUI.backgroundColor = new Color(0.9f, 0.95f, 1f, 1f);
            if (EditorGUILayout.DropdownButton(new GUIContent($"📁 {display}"), FocusType.Keyboard, EditorStyles.toolbarDropDown, GUILayout.Width(180)))
            {
                GenericMenu menu = new GenericMenu();
                var db = ATEditorWorkspaceDatabase.Instance;
                var categories = db.GetCategories();

                foreach (var category in categories)
                {
                    var workspaces = db.GetWorkspacesByCategory(category);
                    foreach (var w in workspaces)
                    {
                        bool isCurrent = ws != null && ws.Id == w.Id;
                        string menuPath = $"{w.Category}/{w.DisplayName}";
                        string id = w.Id;
                        menu.AddItem(new GUIContent(menuPath), isCurrent, () =>
                        {
                            window.SwitchWorkspace(id, true);
                        });
                    }
                }

                menu.AddSeparator("");
                menu.AddItem(new GUIContent("⚙ 工作区管理器..."), false, () =>
                {
                    ATWorkspaceManagerWindow.OpenWindow();
                });
                menu.AddItem(new GUIContent("＋ 新建工作区..."), false, () =>
                {
                    ATWorkspaceManagerWindow.OpenForNewWorkspace();
                });

                menu.ShowAsContext();
            }
            GUI.backgroundColor = oldBg;
        }

        #endregion

        private bool CheckTarget()
        {
            if (state.previewTarget == null)
            {
                window.EnsureWorkspacePreviewTarget();
            }
            if (state.previewTarget == null)
            {
                var ws = state.ActiveWorkspace;
                string wsName = ws != null ? ws.DisplayName : "当前工作区";
                EditorUtility.DisplayDialog("缺少预览对象", $"工作区 '{wsName}' 尚未配置或生成预览 Prefab。\n请在工作区管理中配置'绑定预览 Prefab'。", "确定");
                return false;
            }
            return true;
        }
    }
}

