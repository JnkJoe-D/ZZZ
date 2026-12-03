// 提炼来源：Assets/Editor/Workbench/UI/Common/WorkbenchUIStyles.cs。
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor.Workbench
{
    /// <summary>
    /// 全流程工作台 - UI 统一视觉样式与固定布局常量规范
    /// 集中管理固定尺寸、卡片容器与颜色徽标，杜绝文本长度波动引起的界面跳变。
    /// </summary>
    public static class WorkbenchUIStyles
    {
        // 固定尺寸规范常量
        public const float LabelWidth = 175f;
        public const float FixedButtonSmall = 60f;
        public const float FixedButtonMedium = 85f;
        public const float FixedButtonLarge = 110f;
        public const float FixedRowHeight = 26f;

        // 表格固定列宽规范
        public const float ColIndexWidth = 36f;
        public const float ColNameWidth = 240f;
        public const float ColStatusWidth = 125f;
        public const float ColPathWidth = 280f;
        public const float ColActionWidth = 70f;

        private static GUIStyle _cardBoxStyle;
        private static GUIStyle _cardHeaderStyle;
        private static GUIStyle _badgeStyle;
        private static GUIStyle _tableHeaderContainerStyle;
        private static GUIStyle _tableRowContainerStyle;

        private static GUIStyle _headerTextCenter;
        private static GUIStyle _headerTextLeft;
        private static GUIStyle _cellTextCenter;
        private static GUIStyle _cellTextBoldCenter;
        private static GUIStyle _cellTextLeft;
        private static GUIStyle _cellTextBoldLeft;
        private static GUIStyle _cellTextMiniCenter;
        private static GUIStyle _cellTextMiniLeft;

        public static GUIStyle CardBox
        {
            get
            {
                if (_cardBoxStyle == null)
                {
                    _cardBoxStyle = new GUIStyle("HelpBox")
                    {
                        padding = new RectOffset(12, 12, 8, 10),
                        margin = new RectOffset(4, 4, 4, 6)
                    };
                }
                return _cardBoxStyle;
            }
        }

        public static GUIStyle CardHeader
        {
            get
            {
                if (_cardHeaderStyle == null)
                {
                    _cardHeaderStyle = new GUIStyle(EditorStyles.boldLabel)
                    {
                        fontSize = 12,
                        margin = new RectOffset(0, 0, 0, 4)
                    };
                }
                return _cardHeaderStyle;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // 专为表格设计的死锁样式系统（统一 padding=0, margin=0, clipping=Clip）
        // 确保文本超长时绝不溢出遮挡相邻列，居中对齐时绝对在 Rect 中心
        // ─────────────────────────────────────────────────────────────

        public static GUIStyle HeaderTextCenter => _headerTextCenter ??= new GUIStyle(EditorStyles.miniBoldLabel)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 11,
            clipping = TextClipping.Clip,
            wordWrap = false,
            margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(0, 0, 0, 0)
        };

        public static GUIStyle HeaderTextLeft => _headerTextLeft ??= new GUIStyle(EditorStyles.miniBoldLabel)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = 11,
            clipping = TextClipping.Clip,
            wordWrap = false,
            margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(6, 4, 0, 0)
        };

        public static GUIStyle CellTextCenter => _cellTextCenter ??= new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 11,
            clipping = TextClipping.Clip,
            wordWrap = false,
            margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(0, 0, 0, 0)
        };

        public static GUIStyle CellTextBoldCenter => _cellTextBoldCenter ??= new GUIStyle(EditorStyles.boldLabel)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 11,
            clipping = TextClipping.Clip,
            wordWrap = false,
            margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(0, 0, 0, 0)
        };

        public static GUIStyle CellTextLeft => _cellTextLeft ??= new GUIStyle(EditorStyles.label)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = 11,
            clipping = TextClipping.Clip,
            wordWrap = false,
            margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(6, 4, 0, 0)
        };

        public static GUIStyle CellTextBoldLeft => _cellTextBoldLeft ??= new GUIStyle(EditorStyles.boldLabel)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = 11,
            clipping = TextClipping.Clip,
            wordWrap = false,
            margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(6, 4, 0, 0)
        };

        public static GUIStyle CellTextMiniCenter => _cellTextMiniCenter ??= new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleCenter,
            fontSize = 10,
            clipping = TextClipping.Clip,
            wordWrap = false,
            margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(0, 0, 0, 0)
        };

        public static GUIStyle CellTextMiniLeft => _cellTextMiniLeft ??= new GUIStyle(EditorStyles.miniLabel)
        {
            alignment = TextAnchor.MiddleLeft,
            fontSize = 10,
            clipping = TextClipping.Clip,
            wordWrap = false,
            margin = new RectOffset(0, 0, 0, 0),
            padding = new RectOffset(6, 4, 0, 0)
        };

        // 容器样式（表头与数据行保持完全一致的 4px 左右边距，确保 X 轴严格对齐）
        public static GUIStyle TableHeaderContainer => _tableHeaderContainerStyle ??= new GUIStyle(GUIStyle.none)
        {
            padding = new RectOffset(4, 4, 0, 0),
            margin = new RectOffset(0, 0, 0, 0)
        };

        public static GUIStyle TableRowContainer => _tableRowContainerStyle ??= new GUIStyle(GUIStyle.none)
        {
            padding = new RectOffset(4, 4, 0, 0),
            margin = new RectOffset(0, 0, 0, 0)
        };

        // 旧样式兼容别名
        public static GUIStyle CellLabel => CellTextLeft;
        public static GUIStyle CellBoldLabel => CellTextBoldLeft;
        public static GUIStyle CellMiniLabel => CellTextMiniLeft;
        public static GUIStyle CellCenter => CellTextCenter;
        public static GUIStyle CellBoldCenter => CellTextBoldCenter;
        public static GUIStyle CellMiniCenter => CellTextMiniCenter;
        public static GUIStyle TableHeaderCenter => HeaderTextCenter;
        public static GUIStyle TableHeaderLeft => HeaderTextLeft;
        public static GUIStyle TableHeader => TableHeaderContainer;

        public static GUIStyle BadgeStyle
        {
            get
            {
                if (_badgeStyle == null)
                {
                    _badgeStyle = new GUIStyle(EditorStyles.miniLabel)
                    {
                        alignment = TextAnchor.MiddleCenter,
                        fontStyle = FontStyle.Bold,
                        normal = { textColor = Color.white },
                        clipping = TextClipping.Clip,
                        wordWrap = false,
                        padding = new RectOffset(0, 0, 0, 0),
                        margin = new RectOffset(0, 0, 0, 0)
                    };
                }
                return _badgeStyle;
            }
        }

        // ─────────────────────────────────────────────────────────────
        // 核心表格管线 API：死锁 Rect + 防溢出裁切 + 几何级绝对居中
        // 彻底杜绝嵌套 Scope 导致的列宽漂移与错位问题
        // ─────────────────────────────────────────────────────────────

        /// <summary>
        /// 获取严格死锁尺寸的 Rect（min = max，绝不允许任何元素撑大或压缩当前列）
        /// </summary>
        public static Rect GetFixedRect(float width, float height)
        {
            return GUILayoutUtility.GetRect(width, height,
                GUILayout.Width(width), GUILayout.MinWidth(width), GUILayout.MaxWidth(width),
                GUILayout.Height(height), GUILayout.MinHeight(height), GUILayout.MaxHeight(height));
        }

        /// <summary>
        /// 开启表头行（自动绘制扁平现代背景与底边分割线）
        /// </summary>
        public static Rect BeginTableHeader(float height = 24f)
        {
            Rect rect = EditorGUILayout.BeginHorizontal(TableHeaderContainer, GUILayout.Height(height));
            EditorGUI.DrawRect(rect, new Color(0.18f, 0.18f, 0.20f, 1f));
            EditorGUI.DrawRect(new Rect(rect.x, rect.yMax - 1f, rect.width, 1f), new Color(0.11f, 0.11f, 0.13f, 1f));
            return rect;
        }

        public static void EndTableHeader()
        {
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>
        /// 开启数据行（自动绘制斑马纹背景）
        /// </summary>
        public static Rect BeginTableRow(int index, float rowHeight = FixedRowHeight)
        {
            Rect rect = EditorGUILayout.BeginHorizontal(TableRowContainer, GUILayout.Height(rowHeight));
            if (index % 2 == 1)
            {
                EditorGUI.DrawRect(rect, new Color(0.18f, 0.18f, 0.20f, 0.35f));
            }
            return rect;
        }

        public static void EndTableRow()
        {
            EditorGUILayout.EndHorizontal();
        }

        /// <summary>
        /// 绘制表头单元格（绝对固定宽度，严格居中/居左）
        /// </summary>
        public static void DrawHeaderCell(string title, float width, TextAnchor align = TextAnchor.MiddleCenter, float height = 24f)
        {
            Rect rect = GetFixedRect(width, height);
            GUIStyle style = (align == TextAnchor.MiddleCenter) ? HeaderTextCenter : HeaderTextLeft;
            GUI.Label(rect, title, style);
        }

        /// <summary>
        /// 绘制文本单元格（绝对固定宽度，超出自动裁切，绝不遮挡其他元素）
        /// </summary>
        public static void DrawTextCell(string text, float width, float rowHeight = FixedRowHeight, TextAnchor align = TextAnchor.MiddleCenter, bool bold = false, Color? color = null)
        {
            Rect rect = GetFixedRect(width, rowHeight);
            GUIStyle style;
            if (align == TextAnchor.MiddleCenter)
            {
                style = bold ? CellTextBoldCenter : CellTextCenter;
            }
            else
            {
                style = bold ? CellTextBoldLeft : CellTextLeft;
            }

            Color prev = GUI.contentColor;
            if (color.HasValue) GUI.contentColor = color.Value;
            GUI.Label(rect, text ?? "-", style);
            if (color.HasValue) GUI.contentColor = prev;
        }

        /// <summary>
        /// 绘制状态胶囊徽标单元格（几何精准居中，绝不撑大当前列）
        /// </summary>
        public static void DrawBadgeCell(
            string text,
            Color bgColor,
            Color? highlightBarColor,
            float colWidth,
            float rowHeight = FixedRowHeight,
            float badgeWidth = 95f,
            float badgeHeight = 18f)
        {
            Rect colRect = GetFixedRect(colWidth, rowHeight);
            float actualBadgeWidth = Mathf.Min(badgeWidth, colWidth - 4f);
            float bx = colRect.x + (colWidth - actualBadgeWidth) * 0.5f;
            float by = colRect.y + (rowHeight - badgeHeight) * 0.5f;
            Rect badgeRect = new Rect(bx, by, actualBadgeWidth, badgeHeight);

            EditorGUI.DrawRect(badgeRect, bgColor);
            if (highlightBarColor.HasValue)
            {
                EditorGUI.DrawRect(new Rect(badgeRect.x, badgeRect.y, 3f, badgeRect.height), highlightBarColor.Value);
            }
            GUI.Label(badgeRect, text, BadgeStyle);
        }

        /// <summary>
        /// 绘制只读 ObjectField 引用槽（带图标和名称，支持点击定位，不可拖拽修改，绝对不超出列宽）
        /// </summary>
        public static void DrawReadOnlyObjectFieldCell<T>(
            T obj,
            float colWidth,
            float rowHeight = FixedRowHeight) where T : UnityEngine.Object
        {
            Rect colRect = GetFixedRect(colWidth, rowHeight);
            float fieldWidth = Mathf.Max(20f, colWidth - 8f);
            float fieldHeight = 18f;
            float fx = colRect.x + 4f;
            float fy = colRect.y + (rowHeight - fieldHeight) * 0.5f;
            Rect fieldRect = new Rect(fx, fy, fieldWidth, fieldHeight);

            using (new EditorGUI.DisabledScope(true))
            {
                EditorGUI.ObjectField(fieldRect, obj, typeof(T), false);
            }
        }

        /// <summary>
        /// 绘制单个集成操作按钮（名称为 "操作"，使用 miniPullDown 渲染唯一的原生下三角，几何居中）
        /// </summary>
        public static void DrawOperationMenuCell(
            float colWidth,
            float rowHeight,
            System.Action onOpenMenu,
            float buttonWidth = 56f,
            float buttonHeight = 18f,
            string buttonText = "操作")
        {
            Rect colRect = GetFixedRect(colWidth, rowHeight);
            float bx = colRect.x + (colWidth - buttonWidth) * 0.5f;
            float by = colRect.y + (rowHeight - buttonHeight) * 0.5f;
            Rect btnRect = new Rect(bx, by, buttonWidth, buttonHeight);

            if (GUI.Button(btnRect, buttonText, EditorStyles.miniPullDown))
            {
                GUI.FocusControl(null);
                onOpenMenu?.Invoke();
            }
        }

        // 兼容保留旧签名转发
        public static void DrawCenteredCell(float width, float rowHeight, System.Action drawContent)
        {
            Rect colRect = GetFixedRect(width, rowHeight);
            GUILayout.BeginArea(colRect);
            drawContent?.Invoke();
            GUILayout.EndArea();
        }

        public static void DrawLeftCell(float width, float rowHeight, System.Action drawContent)
        {
            Rect colRect = GetFixedRect(width, rowHeight);
            GUILayout.BeginArea(colRect);
            drawContent?.Invoke();
            GUILayout.EndArea();
        }

        public static void DrawCenteredBadge(
            string text,
            Color bgColor,
            Color? highlightBarColor,
            float colWidth,
            float badgeWidth = 95f,
            float badgeHeight = 18f,
            float rowHeight = FixedRowHeight)
        {
            DrawBadgeCell(text, bgColor, highlightBarColor, colWidth, rowHeight, badgeWidth, badgeHeight);
        }

        public static void DrawOperationMenuButton(
            float colWidth,
            float rowHeight,
            System.Action onOpenMenu,
            float buttonWidth = 56f,
            float buttonHeight = 18f,
            string buttonText = "操作")
        {
            DrawOperationMenuCell(colWidth, rowHeight, onOpenMenu, buttonWidth, buttonHeight, buttonText);
        }

        public static void DrawReadOnlyObjectField<T>(
            T obj,
            float width,
            float rowHeight) where T : UnityEngine.Object
        {
            DrawReadOnlyObjectFieldCell(obj, width, rowHeight);
        }

        /// <summary>
        /// 绘制四级来源固定徽标（固定 80px 宽，固定 18px 高）
        /// </summary>


        /// <summary>
        /// 绘制状态固定徽标（固定宽度，固定高度）
        /// </summary>
        public static void DrawStatusBadge(bool ok, string text, float width = 75f)
        {
            Color color = ok
                ? new Color(0.18f, 0.58f, 0.32f, 0.9f) // 绿
                : new Color(0.85f, 0.25f, 0.2f, 0.9f); // 红

            var rect = GUILayoutUtility.GetRect(width, 18f, GUILayout.Width(width), GUILayout.Height(18f));
            EditorGUI.DrawRect(rect, color);
            GUI.Label(rect, text, BadgeStyle);
        }

        private static GUIStyle _readOnlyTextStyle;
        private static GUIStyle _statTitleStyle;

        public static GUIStyle ReadOnlyTextStyle
        {
            get
            {
                if (_readOnlyTextStyle == null)
                {
                    _readOnlyTextStyle = new GUIStyle(EditorStyles.label)
                    {
                        alignment = TextAnchor.MiddleLeft,
                        fontSize = 12,
                        clipping = TextClipping.Clip
                    };
                }
                return _readOnlyTextStyle;
            }
        }

        public static GUIStyle StatTitleStyle
        {
            get
            {
                if (_statTitleStyle == null)
                {
                    _statTitleStyle = new GUIStyle(EditorStyles.boldLabel)
                    {
                        fontSize = 11,
                        alignment = TextAnchor.MiddleLeft,
                        margin = new RectOffset(0, 0, 2, 0)
                    };
                }
                return _statTitleStyle;
            }
        }

        /// <summary>
        /// 绘制统计数据卡片（支持响应式自适应宽度与固定宽度，抗挤压、抗跳变、防止中文字体截断）
        /// </summary>
        public static void DrawStatCard(string title, string countText, string subText, float width, Color accentColor)
        {
            if (width > 0f)
            {
                EditorGUILayout.BeginVertical(CardBox, GUILayout.Width(width), GUILayout.MinHeight(74f));
            }
            else
            {
                EditorGUILayout.BeginVertical(CardBox, GUILayout.MinWidth(80f), GUILayout.ExpandWidth(true), GUILayout.MinHeight(74f));
            }

            {
                Rect barRect = EditorGUILayout.GetControlRect(false, 3f);
                EditorGUI.DrawRect(barRect, accentColor);
                GUILayout.Space(2f);

                EditorGUILayout.LabelField(title, StatTitleStyle, GUILayout.Height(18f));
                EditorGUILayout.LabelField(countText, EditorStyles.boldLabel, GUILayout.Height(20f));
                if (!string.IsNullOrEmpty(subText))
                {
                    EditorGUILayout.LabelField(subText, EditorStyles.wordWrappedMiniLabel);
                }
            }
            EditorGUILayout.EndVertical();
        }

        /// <summary>
        /// 绘制明确的只读属性行（去除文本输入框的伪编辑边框，附带快捷复制按钮）
        /// </summary>




        /// <summary>
        /// 开始卡片分组
        /// </summary>
        public static void BeginCard(string headerTitle)
        {
            BeginCard(headerTitle, null);
        }

        /// <summary>
        /// 开始卡片分组（支持在标题同一行最右侧渲染按钮等自定义操作）
        /// </summary>
        public static void BeginCard(string headerTitle, System.Action drawHeaderRight)
        {
            EditorGUILayout.BeginVertical(CardBox);
            if (!string.IsNullOrEmpty(headerTitle) || drawHeaderRight != null)
            {
                using (new EditorGUILayout.HorizontalScope(GUILayout.Height(20f)))
                {
                    if (!string.IsNullOrEmpty(headerTitle))
                    {
                        EditorGUILayout.LabelField(headerTitle, CardHeader);
                    }
                    GUILayout.FlexibleSpace();
                    drawHeaderRight?.Invoke();
                }
                EditorGUILayout.Space(2f);
            }
        }

        /// <summary>
        /// 结束卡片分组
        /// </summary>
        public static void EndCard()
        {
            EditorGUILayout.EndVertical();
            EditorGUILayout.Space(4f);
        }
    }

    /// <summary>
    /// 工作台通用操作下拉菜单构造器壳子，便于跨模块、跨页面统一复用
    /// </summary>
    public sealed class WorkbenchMenuBuilder
    {
        private readonly System.Collections.Generic.List<(string label, bool enabled, System.Action action)> _items = new();

        public WorkbenchMenuBuilder Add(string label, System.Action action, bool enabled = true)
        {
            if (!string.IsNullOrEmpty(label))
            {
                _items.Add((label, enabled, action));
            }
            return this;
        }

        public WorkbenchMenuBuilder AddDisabled(string label)
        {
            if (!string.IsNullOrEmpty(label))
            {
                _items.Add((label, false, null));
            }
            return this;
        }

        public WorkbenchMenuBuilder AddSeparator(string path = "")
        {
            _items.Add((path, false, null));
            return this;
        }

        public void ShowAsContext()
        {
            var menu = new GenericMenu();
            if (_items.Count == 0)
            {
                menu.AddDisabledItem(new GUIContent("无可用操作"));
            }
            else
            {
                foreach (var item in _items)
                {
                    if (string.IsNullOrEmpty(item.label) && item.action == null)
                    {
                        menu.AddSeparator(string.Empty);
                    }
                    else if (item.enabled && item.action != null)
                    {
                        menu.AddItem(new GUIContent(item.label), false, () => item.action());
                    }
                    else
                    {
                        menu.AddDisabledItem(new GUIContent(item.label));
                    }
                }
            }
            menu.ShowAsContext();
        }
    }
}
