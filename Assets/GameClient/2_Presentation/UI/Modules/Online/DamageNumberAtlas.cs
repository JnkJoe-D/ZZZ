using System;
using UnityEngine;

namespace Game.UI
{
    internal enum DamageTitle { None, Freeze, Shatter, Shock, Disorder }

    /// <summary>04-D 图集按左上像素坐标导出。加载一次，运行期间直接使用缓存的 UV 和字距。</summary>
    internal sealed class DamageNumberAtlas
    {
#pragma warning disable CS0649 // 由 JsonUtility 填充
        [Serializable] internal sealed class Slice
        {
            public int x, y, w, h;
            [NonSerialized] public Rect UV;

            internal bool Prepare(int width, int height)
            {
                if (x < 0 || y < 0 || w <= 0 || h <= 0 || x > width - w || y > height - h) return false;
                UV = new Rect((float)x / width, 1f - (float)(y + h) / height, (float)w / width, (float)h / height);
                return true;
            }
        }

        [Serializable] internal sealed class Glyph
        {
            public string symbol;
            public Slice body, edge;
            public int[] advance;
        }

        [Serializable] private sealed class Font { public string key; public Glyph[] glyphs; }
        [Serializable] private sealed class Style { public string key, font, top, bottom; }
        [Serializable] private sealed class Sheet
        {
            public int width, height, faceHeight, normalHeight, critHeight, titleHeight;
            public Glyph[] titles;
            public float canvasScale;
            public string origin;
            public Font[] fonts;
            public Style[] styles;
        }
#pragma warning restore CS0649

        internal readonly Texture2D Texture;
        internal readonly float Scale, CriticalScale, TitleScale;
        private readonly Glyph[] _titles = new Glyph[5];
        internal Glyph Title(DamageTitle key) => _titles[(int)key];
        private readonly Face _neutral, _physical, _electric, _ice;

        internal sealed class Face
        {
            internal readonly Glyph[] Glyphs;
            internal readonly Color32 Top, Bottom;

            internal Face(Glyph[] glyphs, Color top, Color bottom)
            {
                Glyphs = glyphs;
                Top = top;
                Bottom = bottom;
            }
        }

        private DamageNumberAtlas(Texture2D texture, Sheet sheet, Face neutral, Face physical, Face electric, Face ice)
        {
            Texture = texture;
            Scale = sheet.normalHeight * sheet.canvasScale / sheet.faceHeight;
            CriticalScale = sheet.critHeight * sheet.canvasScale / sheet.faceHeight;
            TitleScale = sheet.titleHeight * sheet.canvasScale / sheet.faceHeight;
            if (sheet.titles != null)
            {
                foreach (var title in sheet.titles)
                {
                    if (title?.body == null || title.edge == null ||
                        !Enum.TryParse(title.symbol, out DamageTitle key) || (uint)key >= _titles.Length || key == DamageTitle.None ||
                        !title.body.Prepare(sheet.width, sheet.height) || !title.edge.Prepare(sheet.width, sheet.height) ||
                        title.body.w != title.edge.w || title.body.h != title.edge.h) continue;
                    _titles[(int)key] = title;
                }
            }
            _neutral = neutral;
            _physical = physical;
            _electric = electric;
            _ice = ice;
        }

        // 冰伤复用物理字形，字面渐变与电伤、未知属性分开配置。
        internal Face Select(cfg.ZZZ.ElementType element) => element switch
        {
            cfg.ZZZ.ElementType.Physical => _physical,
            cfg.ZZZ.ElementType.Electric => _electric,
            cfg.ZZZ.ElementType.Ice => _ice,
            _ => _neutral
        };

        internal static DamageNumberAtlas Load(Texture2D texture, TextAsset metrics)
        {
            if (!texture || !metrics) return null;
            Sheet sheet;
            try { sheet = JsonUtility.FromJson<Sheet>(metrics.text); }
            catch (ArgumentException) { return null; }
            if (sheet?.origin != "top-left" || sheet.width != texture.width || sheet.height != texture.height ||
                sheet.faceHeight <= 0 || sheet.normalHeight <= 0 || sheet.critHeight <= 0 || sheet.canvasScale <= 0 ||
                sheet.styles == null || sheet.fonts == null) return null;

            var neutral = ReadFace(sheet, "Neutral");
            var physical = ReadFace(sheet, "Physical");
            var electric = ReadFace(sheet, "Electric");
            var ice = ReadFace(sheet, "Ice");
            return neutral == null || physical == null || electric == null
                ? null : new DamageNumberAtlas(texture, sheet, neutral, physical, electric, ice ?? neutral);
        }

        private static Face ReadFace(Sheet sheet, string key)
        {
            var style = Array.Find(sheet.styles, s => s?.key == key);
            if (style == null || !ColorUtility.TryParseHtmlString(style.top, out var top) ||
                !ColorUtility.TryParseHtmlString(style.bottom, out var bottom)) return null;
            var digits = Array.Find(sheet.fonts, f => f?.key == style.font)?.glyphs;
            if (digits == null || digits.Length < 11) return null;
            for (int i = 0; i < 11; i++)
            {
                var g = digits[i];
                if (g?.symbol != (i == 10 ? "!" : i.ToString()) || g.advance == null || g.advance.Length < 11 ||
                    g.body == null || g.edge == null || !g.body.Prepare(sheet.width, sheet.height) ||
                    !g.edge.Prepare(sheet.width, sheet.height) || g.body.w != g.edge.w || g.body.h != g.edge.h)
                    return null;
            }
            return new Face(digits, top, bottom);
        }
    }
}
