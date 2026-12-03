using System;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;

namespace ActionSystem.Editor
{
    public sealed class SelectionPopupItem
    {
        public string DisplayName { get; }
        public string Subtitle { get; }
        public string BadgeText { get; }
        public Color? BadgeColor { get; }
        public string SearchText { get; }
        public object Value { get; }
        public Texture2D Icon { get; }
        public bool IsDisabled { get; }
        public string Tooltip { get; }

        public SelectionPopupItem(string displayName, object value, string searchText = null)
        {
            DisplayName = displayName;
            Value = value;
            SearchText = searchText ?? displayName;
        }

        public SelectionPopupItem(
            string displayName,
            object value,
            string subtitle,
            string badgeText = null,
            Color? badgeColor = null,
            string searchText = null,
            Texture2D icon = null,
            bool isDisabled = false,
            string tooltip = null)
        {
            DisplayName = displayName;
            Value = value;
            Subtitle = subtitle;
            BadgeText = badgeText;
            BadgeColor = badgeColor;
            SearchText = searchText ?? $"{displayName} {subtitle} {badgeText}";
            Icon = icon;
            IsDisabled = isDisabled;
            Tooltip = tooltip;
        }
    }

    public sealed class SelectionPopupPage
    {
        public string Name { get; }
        public IReadOnlyList<SelectionPopupItem> Items { get; }
        public string BadgeText { get; }

        public SelectionPopupPage(string name, IReadOnlyList<SelectionPopupItem> items, string badgeText = null)
        {
            Name = name;
            Items = items;
            BadgeText = badgeText;
        }
    }

    /// <summary>
    /// 现代化通用选择面板：
    /// 支持搜索过滤、分类页签、富文本元数据、主副标题、状态徽章、高亮指示条与完整键盘导航。
    /// </summary>
    public class SelectionPopup : PopupWindowContent
    {
        private readonly IReadOnlyList<SelectionPopupPage> _pages;
        private readonly Action<SelectionPopupItem> _onSelected;
        private readonly object _selectedValue;
        private readonly Vector2 _windowSize;
        private readonly List<SelectionPopupItem> _results = new();

        private string _search = string.Empty;
        private int _page;
        private int _highlighted;
        private Vector2 _scroll;
        private Vector2 _tabScroll;
        private bool _focusSearch = true;
        private bool _scrollToHighlight;

        // 样式缓存
        private static GUIStyle _searchFieldStyle;
        private static GUIStyle _titleStyle;
        private static GUIStyle _subtitleStyle;
        private static GUIStyle _badgeStyle;
        private static GUIStyle _tabActiveStyle;
        private static GUIStyle _tabInactiveStyle;

        private static readonly Color BgColor = new Color(0.18f, 0.18f, 0.20f, 0.98f);
        private static readonly Color HeaderBgColor = new Color(0.14f, 0.14f, 0.16f, 1f);
        private static readonly Color BorderColor = new Color(0.28f, 0.28f, 0.32f, 0.6f);
        private static readonly Color HoverColor = new Color(0.26f, 0.30f, 0.38f, 0.45f);
        private static readonly Color HighlightBgColor = new Color(0.20f, 0.45f, 0.75f, 0.28f);
        private static readonly Color AccentLineColor = new Color(0.35f, 0.70f, 1.0f, 1f);
        private static readonly Color CheckedColor = new Color(0.30f, 0.85f, 0.45f, 1f);
        private static readonly Color SubtitleColor = new Color(0.65f, 0.65f, 0.68f, 1f);

        public SelectionPopup(
            IReadOnlyList<SelectionPopupPage> pages,
            Action<SelectionPopupItem> onSelected,
            object selectedValue = null,
            Vector2? windowSize = null)
        {
            _pages = pages ?? Array.Empty<SelectionPopupPage>();
            _onSelected = onSelected;
            _selectedValue = selectedValue;
            _windowSize = windowSize ?? new Vector2(480f, 380f);
            RebuildResults();
        }

        public override Vector2 GetWindowSize() => _windowSize;

        public override void OnGUI(Rect rect)
        {
            InitStyles();
            HandleKeyboard();

            // 绘制整体深色背景与细边框
            EditorGUI.DrawRect(rect, BgColor);

            // 1. 顶部 Header 区域（搜索框 + 结果计数）
            Rect headerRect = new Rect(0f, 0f, rect.width, 42f);
            EditorGUI.DrawRect(headerRect, HeaderBgColor);
            EditorGUI.DrawRect(new Rect(0f, 41f, rect.width, 1f), BorderColor);

            float searchWidth = rect.width - 90f;
            Rect searchRect = new Rect(10f, 10f, searchWidth, 22f);

            GUI.SetNextControlName("SelectionSearchField");
            EditorGUI.BeginChangeCheck();
            _search = EditorGUI.TextField(searchRect, _search, _searchFieldStyle);
            if (EditorGUI.EndChangeCheck())
            {
                RebuildResults();
            }

            if (_focusSearch)
            {
                EditorGUI.FocusTextInControl("SelectionSearchField");
                _focusSearch = false;
            }

            // 清空按钮
            if (!string.IsNullOrEmpty(_search))
            {
                Rect clearRect = new Rect(searchRect.xMax - 20f, searchRect.y + 2f, 18f, 18f);
                if (GUI.Button(clearRect, "✕", EditorStyles.miniLabel))
                {
                    _search = string.Empty;
                    GUI.FocusControl(null);
                    RebuildResults();
                }
            }

            // 结果计数徽标
            Rect countRect = new Rect(searchRect.xMax + 6f, 10f, rect.width - searchRect.xMax - 16f, 22f);
            GUI.Label(countRect, $"{_results.Count} 项", EditorStyles.miniLabel);

            float currentY = 44f;

            // 2. 分类页签栏（横向滚动）
            if (_pages.Count > 1)
            {
                Rect tabAreaRect = new Rect(0f, currentY, rect.width, 32f);
                EditorGUI.DrawRect(tabAreaRect, new Color(0.16f, 0.16f, 0.18f, 0.9f));
                EditorGUI.DrawRect(new Rect(0f, currentY + 31f, rect.width, 1f), BorderColor);

                Rect tabScrollRect = new Rect(6f, currentY + 2f, rect.width - 12f, 28f);
                _tabScroll = GUI.BeginScrollView(tabScrollRect, _tabScroll,
                    new Rect(0f, 0f, CalculateTabTotalWidth(), 26f), false, false);

                float tabX = 0f;
                for (int i = 0; i < _pages.Count; i++)
                {
                    var page = _pages[i];
                    string label = string.IsNullOrEmpty(page.BadgeText)
                        ? $"{page.Name} ({page.Items.Count})"
                        : $"{page.Name} [{page.BadgeText}]";

                    GUIContent tabContent = new GUIContent(label);
                    float tabWidth = Mathf.Max(60f, _tabActiveStyle.CalcSize(tabContent).x + 16f);
                    Rect tabBtnRect = new Rect(tabX, 1f, tabWidth, 24f);

                    bool isCurrent = _page == i;
                    if (GUI.Button(tabBtnRect, tabContent, isCurrent ? _tabActiveStyle : _tabInactiveStyle))
                    {
                        if (_page != i)
                        {
                            _page = i;
                            RebuildResults();
                        }
                    }

                    if (isCurrent)
                    {
                        // 活跃页签下方高亮强调线
                        EditorGUI.DrawRect(new Rect(tabBtnRect.x + 4f, tabBtnRect.yMax - 2f, tabBtnRect.width - 8f, 2f), AccentLineColor);
                    }

                    tabX += tabWidth + 4f;
                }
                GUI.EndScrollView();

                currentY += 34f;
            }

            // 3. 结果列表滚动区域
            Rect listRect = new Rect(0f, currentY, rect.width, rect.height - currentY);
            float totalContentHeight = CalculateTotalContentHeight();
            Rect contentRect = new Rect(0f, 0f, Mathf.Max(0f, listRect.width - 16f), totalContentHeight);

            // 自动滚动到高亮项
            if (_scrollToHighlight && Event.current.type == EventType.Repaint)
            {
                float targetY = GetItemTopY(_highlighted);
                float itemH = GetItemHeight(_highlighted);
                if (targetY < _scroll.y) _scroll.y = targetY;
                else if (targetY + itemH > _scroll.y + listRect.height)
                    _scroll.y = targetY + itemH - listRect.height;
                _scrollToHighlight = false;
            }

            _scroll = GUI.BeginScrollView(listRect, _scroll, contentRect);

            if (_results.Count == 0)
            {
                Rect emptyRect = new Rect(20f, 30f, contentRect.width - 40f, 30f);
                GUI.Label(emptyRect, "没有找到匹配的选项", EditorStyles.centeredGreyMiniLabel);
            }
            else
            {
                float itemY = 0f;
                Vector2 mousePos = Event.current.mousePosition;

                for (int i = 0; i < _results.Count; i++)
                {
                    var item = _results[i];
                    float rowH = GetItemHeight(i);
                    Rect rowRect = new Rect(4f, itemY, contentRect.width - 8f, rowH - 2f);

                    bool isHighlighted = i == _highlighted;
                    bool isHovered = rowRect.Contains(mousePos);
                    bool isSelected = IsItemMatchesSelected(item);

                    // 绘制背景
                    if (isHighlighted)
                    {
                        EditorGUI.DrawRect(rowRect, HighlightBgColor);
                        // 绘制左侧高亮强调条
                        EditorGUI.DrawRect(new Rect(rowRect.x, rowRect.y, 4f, rowRect.height), AccentLineColor);
                    }
                    else if (isHovered && !item.IsDisabled)
                    {
                        EditorGUI.DrawRect(rowRect, HoverColor);
                    }

                    // 底部分割细线
                    EditorGUI.DrawRect(new Rect(rowRect.x + 8f, rowRect.yMax, rowRect.width - 16f, 1f),
                        new Color(0.24f, 0.24f, 0.26f, 0.4f));

                    // 绘制选中复选状态
                    Rect checkRect = new Rect(rowRect.x + 8f, rowRect.y + (rowH - 18f) * 0.5f, 18f, 18f);
                    if (isSelected)
                    {
                        Color prevColor = GUI.color;
                        GUI.color = CheckedColor;
                        GUI.Label(checkRect, "✓", EditorStyles.boldLabel);
                        GUI.color = prevColor;
                    }

                    float contentLeft = checkRect.xMax + 4f;

                    // 绘制图标
                    if (item.Icon != null)
                    {
                        Rect iconRect = new Rect(contentLeft, rowRect.y + (rowH - 18f) * 0.5f, 18f, 18f);
                        GUI.DrawTexture(iconRect, item.Icon, ScaleMode.ScaleToFit);
                        contentLeft += 22f;
                    }

                    // 绘制右侧 Badge 徽章
                    float contentRight = rowRect.xMax - 6f;
                    if (!string.IsNullOrEmpty(item.BadgeText))
                    {
                        Color badgeColor = item.BadgeColor ?? new Color(0.25f, 0.55f, 0.85f, 0.85f);
                        GUIContent badgeContent = new GUIContent(item.BadgeText);
                        float badgeWidth = _badgeStyle.CalcSize(badgeContent).x + 12f;
                        Rect badgeRect = new Rect(contentRight - badgeWidth, rowRect.y + (rowH - 18f) * 0.5f, badgeWidth, 18f);

                        // 绘制圆角胶囊背景
                        EditorGUI.DrawRect(badgeRect, new Color(badgeColor.r, badgeColor.g, badgeColor.b, 0.25f));
                        EditorGUI.DrawRect(new Rect(badgeRect.x, badgeRect.y, 2f, badgeRect.height), badgeColor);

                        Color prevC = GUI.color;
                        GUI.color = badgeColor;
                        GUI.Label(badgeRect, badgeContent, _badgeStyle);
                        GUI.color = prevC;

                        contentRight -= badgeWidth + 8f;
                    }

                    // 绘制主标题与副标题
                    float textWidth = Mathf.Max(50f, contentRight - contentLeft);
                    if (string.IsNullOrEmpty(item.Subtitle))
                    {
                        // 纯单行标题
                        Rect titleRect = new Rect(contentLeft, rowRect.y + (rowH - 20f) * 0.5f, textWidth, 20f);
                        GUI.Label(titleRect, new GUIContent(item.DisplayName, item.Tooltip ?? item.SearchText), _titleStyle);
                    }
                    else
                    {
                        // 双行展示：主标题 + 副标题
                        Rect titleRect = new Rect(contentLeft, rowRect.y + 3f, textWidth, 18f);
                        Rect subtitleRect = new Rect(contentLeft, rowRect.y + 20f, textWidth, 16f);

                        GUI.Label(titleRect, new GUIContent(item.DisplayName, item.Tooltip ?? item.SearchText), _titleStyle);
                        GUI.Label(subtitleRect, new GUIContent(item.Subtitle, item.Tooltip ?? item.SearchText), _subtitleStyle);
                    }

                    // 处理点击
                    if (!item.IsDisabled && Event.current.type == EventType.MouseDown && rowRect.Contains(Event.current.mousePosition))
                    {
                        Select(item);
                        Event.current.Use();
                    }

                    itemY += rowH;
                }
            }

            GUI.EndScrollView();
        }

        private float CalculateTabTotalWidth()
        {
            float w = 0f;
            for (int i = 0; i < _pages.Count; i++)
            {
                string label = $"{_pages[i].Name} ({_pages[i].Items.Count})";
                w += _tabActiveStyle.CalcSize(new GUIContent(label)).x + 20f;
            }
            return Mathf.Max(w, 100f);
        }

        private float CalculateTotalContentHeight()
        {
            float h = 0f;
            for (int i = 0; i < _results.Count; i++)
            {
                h += GetItemHeight(i);
            }
            return Mathf.Max(h, 40f);
        }

        private float GetItemHeight(int index)
        {
            if (index < 0 || index >= _results.Count) return 28f;
            return string.IsNullOrEmpty(_results[index].Subtitle) ? 28f : 40f;
        }

        private float GetItemTopY(int index)
        {
            float y = 0f;
            for (int i = 0; i < index && i < _results.Count; i++)
            {
                y += GetItemHeight(i);
            }
            return y;
        }

        private bool IsItemMatchesSelected(SelectionPopupItem item)
        {
            if (item == null) return false;
            if (item.Value == null && _selectedValue == null) return true;
            return Equals(item.Value, _selectedValue);
        }

        private void RebuildResults()
        {
            _results.Clear();
            if (_pages.Count > 0 && _page >= 0 && _page < _pages.Count)
            {
                string searchLower = _search?.Trim().ToLowerInvariant() ?? string.Empty;
                foreach (var item in _pages[_page].Items)
                {
                    if (string.IsNullOrEmpty(searchLower) ||
                        (item.DisplayName != null && item.DisplayName.ToLowerInvariant().Contains(searchLower)) ||
                        (item.SearchText != null && item.SearchText.ToLowerInvariant().Contains(searchLower)) ||
                        (item.Subtitle != null && item.Subtitle.ToLowerInvariant().Contains(searchLower)) ||
                        (item.BadgeText != null && item.BadgeText.ToLowerInvariant().Contains(searchLower)))
                    {
                        _results.Add(item);
                    }
                }
            }

            _highlighted = Mathf.Max(0, _results.FindIndex(IsItemMatchesSelected));
            _scroll = Vector2.zero;
            _scrollToHighlight = true;
        }

        private void HandleKeyboard()
        {
            var evt = Event.current;
            if (evt.type != EventType.KeyDown) return;

            if (evt.keyCode == KeyCode.Escape)
            {
                editorWindow.Close();
                evt.Use();
            }
            else if (evt.keyCode == KeyCode.DownArrow)
            {
                _highlighted = Mathf.Clamp(_highlighted + 1, 0, Mathf.Max(0, _results.Count - 1));
                _scrollToHighlight = true;
                evt.Use();
                editorWindow.Repaint();
            }
            else if (evt.keyCode == KeyCode.UpArrow)
            {
                _highlighted = Mathf.Clamp(_highlighted - 1, 0, Mathf.Max(0, _results.Count - 1));
                _scrollToHighlight = true;
                evt.Use();
                editorWindow.Repaint();
            }
            else if (evt.keyCode == KeyCode.Return || evt.keyCode == KeyCode.KeypadEnter)
            {
                evt.Use();
                if (_results.Count > 0 && _highlighted >= 0 && _highlighted < _results.Count)
                {
                    var item = _results[_highlighted];
                    if (!item.IsDisabled) Select(item);
                }
            }
        }

        private void Select(SelectionPopupItem item)
        {
            _onSelected?.Invoke(item);
            editorWindow.Close();
            GUIUtility.ExitGUI();
        }

        private static void InitStyles()
        {
            if (_searchFieldStyle == null)
            {
                _searchFieldStyle = new GUIStyle(EditorStyles.toolbarSearchField)
                {
                    fontSize = 12,
                    fixedHeight = 22f
                };
            }

            if (_titleStyle == null)
            {
                _titleStyle = new GUIStyle(EditorStyles.label)
                {
                    fontSize = 12,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = new Color(0.92f, 0.92f, 0.94f, 1f) }
                };
            }

            if (_subtitleStyle == null)
            {
                _subtitleStyle = new GUIStyle(EditorStyles.miniLabel)
                {
                    fontSize = 10,
                    normal = { textColor = SubtitleColor }
                };
            }

            if (_badgeStyle == null)
            {
                _badgeStyle = new GUIStyle(EditorStyles.miniBoldLabel)
                {
                    alignment = TextAnchor.MiddleCenter,
                    fontSize = 9
                };
            }

            if (_tabActiveStyle == null)
            {
                _tabActiveStyle = new GUIStyle(EditorStyles.miniButton)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Bold,
                    normal = { textColor = Color.white }
                };
            }

            if (_tabInactiveStyle == null)
            {
                _tabInactiveStyle = new GUIStyle(EditorStyles.miniButton)
                {
                    fontSize = 11,
                    fontStyle = FontStyle.Normal,
                    normal = { textColor = new Color(0.7f, 0.7f, 0.75f, 1f) }
                };
            }
        }
    }
}

