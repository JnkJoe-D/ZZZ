using cfg.ZZZ;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    // 与跳字共用图集，物理仅用现有 TMP 字库补一个“物”字。
    internal sealed class EnemyBuildupReadout : MaskableGraphic
    {
        private const float Unit = 19f / 80;
        private readonly int[] _digits = new int[3];
        private DamageNumberAtlas _atlas;
        private TMP_Text _physical;
        private ElementType _element;
        private int _percent;
        public override Texture mainTexture => _atlas?.Texture ?? Texture2D.whiteTexture;

        internal static EnemyBuildupReadout Create(RectTransform parent, TMP_FontAsset font, DamageNumberAtlas atlas)
        {
            var root = new GameObject("Anomaly Progress", typeof(RectTransform), typeof(CanvasRenderer));
            root.SetActive(false);
            root.layer = parent.gameObject.layer;
            root.transform.SetParent(parent, false);
            var label = root.AddComponent<EnemyBuildupReadout>();
            label.raycastTarget = false;
            label.maskable = false;
            label._atlas = atlas;
            label.rectTransform.anchorMin = label.rectTransform.anchorMax = parent.pivot;
            label.rectTransform.sizeDelta = new Vector2(74, 30);

            var text = new GameObject("Physical", typeof(RectTransform));
            text.layer = root.layer;
            text.transform.SetParent(root.transform, false);
            var prefix = text.AddComponent<TextMeshProUGUI>();
            prefix.font = font;
            prefix.text = "物";
            prefix.fontStyle = FontStyles.Bold | FontStyles.Italic;
            prefix.fontSize = 20;
            prefix.color = atlas.Select(ElementType.Physical).Top;
            prefix.alignment = TextAlignmentOptions.Center;
            prefix.rectTransform.sizeDelta = new Vector2(26, 30);
            prefix.rectTransform.anchoredPosition = new Vector2(-10, 1);
            prefix.raycastTarget = false;
            label._physical = prefix;
            return label;
        }

        internal void Present(ElementType element, int percent, float x)
        {
            if (element is not (ElementType.Ice or ElementType.Electric or ElementType.Physical))
            {
                if (gameObject.activeSelf) gameObject.SetActive(false);
                return;
            }
            if (rectTransform.anchoredPosition.x != x)
                rectTransform.anchoredPosition = new Vector2(x, 1);
            if (_element != element || _percent != percent)
            {
                _element = element;
                _percent = percent;
                _physical.gameObject.SetActive(element == ElementType.Physical);
                SetVerticesDirty();
            }
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var face = _atlas.Select(_element);
            int count = _percent == 100 ? 3 : _percent >= 10 ? 2 : 1;
            int value = _percent;
            for (int i = count - 1; i >= 0; i--)
            {
                _digits[i] = value % 10;
                value /= 10;
            }
            float width = face.Glyphs[_digits[count - 1]].body.w * Unit;
            for (int i = 0; i < count - 1; i++)
                width += face.Glyphs[_digits[i]].advance[_digits[i + 1]] * Unit;
            float pen = (24f - width) * .5f;
            if (_element != ElementType.Physical)
            {
                // “碎冰”和“感电”的第二个字均为 74×78，斜切 UV 避开前字与右侧叹号。
                var title = _atlas.Title(_element == ElementType.Ice ? DamageTitle.Shatter : DamageTitle.Shock);
                if (title != null)
                {
                    var r = title.body;
                    var uv = new Rect((r.x + 89f) / _atlas.Texture.width, r.UV.yMin + 12f / _atlas.Texture.height,
                        78f / _atlas.Texture.width, 80f / _atlas.Texture.height);
                    Quad(mesh, face, pen - 23, 78 * Unit, 19, uv, 12 * Unit, 12f / _atlas.Texture.width);
                }
            }
            for (int i = 0; i < count; i++)
            {
                var glyph = face.Glyphs[_digits[i]];
                Quad(mesh, face, pen, glyph.body.w * Unit, glyph.body.h * Unit, glyph.body.UV, 0, 0);
                if (i + 1 < count) pen += glyph.advance[_digits[i + 1]] * Unit;
            }
        }

        private static void Quad(VertexHelper mesh, DamageNumberAtlas.Face face, float x, float w, float h,
            Rect uv, float shear, float uvShear)
        {
            int v = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x, -h / 2), face.Bottom, uv.min);
            mesh.AddVert(new Vector3(x + shear, h / 2), face.Top, new Vector2(uv.xMin + uvShear, uv.yMax));
            mesh.AddVert(new Vector3(x + w + shear, h / 2), face.Top, new Vector2(uv.xMax + uvShear, uv.yMax));
            mesh.AddVert(new Vector3(x + w, -h / 2), face.Bottom, new Vector2(uv.xMax, uv.yMin));
            mesh.AddTriangle(v, v + 1, v + 2);
            mesh.AddTriangle(v + 2, v + 3, v);
        }
    }
}
