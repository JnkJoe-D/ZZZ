using ElementType = cfg.ZZZ.ElementType;
using TMPro;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>世界空间敌人浮标。以状态条中心为局部原点，圆点锚定怪物胸口。</summary>
    internal sealed class OnlineEnemyGauge : MaskableGraphic
    {
        private const float Height = 30f;
        private static readonly Color32 Ink = new(10, 12, 18, 255);
        private static readonly Color32 Gold = new(255, 180, 36, 255);
        private static readonly Color32 Stun = new(255, 103, 44, 255);
        private TMP_Text _number;
        private EnemyBuildupReadout _readout;
        private const float ReadoutX = 150f;
        private ElementType _element;
        private int _progress;

        internal void AttachBuildup(DamageNumberAtlas atlas)
        {
            _readout = EnemyBuildupReadout.Create(rectTransform, _number.font, atlas);
        }

        private float _health;
        private int _daze = -1;
        private bool _locked;
        private bool _stunned;
        private static readonly Color32 Ice = new(177, 231, 255, 255);
        private static readonly Color32 Electric = new(34, 160, 255, 255);
        // 图形局部单位换算到米。整个浮标随距离缩放，端点不按屏幕边缘翻转。
        private const float MetresPerUnit = .005f;
        private static readonly Vector2 Dot = new(-158f, -52f);
        private Canvas _worldCanvas;
        private EnemyGaugePass _pass;

        internal static OnlineEnemyGauge Create(Transform parent, TMP_FontAsset font)
        {
            int layer = LayerMask.NameToLayer("EnemyGauge");
            var root = new GameObject("Enemy Status", typeof(RectTransform), typeof(Canvas), typeof(CanvasRenderer));
            root.SetActive(false);
            root.layer = layer;
            root.transform.SetParent(parent, false);
            var canvas = root.GetComponent<Canvas>();
            canvas.renderMode = RenderMode.WorldSpace;
            canvas.additionalShaderChannels |= AdditionalCanvasShaderChannels.TexCoord1 |
                AdditionalCanvasShaderChannels.Normal | AdditionalCanvasShaderChannels.Tangent;
            var gauge = root.AddComponent<OnlineEnemyGauge>();
            gauge._worldCanvas = canvas;
            gauge._pass = new EnemyGaugePass(gauge.rectTransform);
            gauge.raycastTarget = false;
            // 包住左下的圆点与引线，条形中心仍作为局部坐标原点。
            gauge.rectTransform.sizeDelta = new Vector2(366f, 84f);
            gauge.rectTransform.pivot = new Vector2(172f / 366f, 66f / 84f);

            var label = new GameObject("Daze", typeof(RectTransform));
            label.layer = layer;
            label.transform.SetParent(root.transform, false);
            var number = label.AddComponent<TextMeshProUGUI>();
            number.rectTransform.anchorMin = number.rectTransform.anchorMax = gauge.rectTransform.pivot;
            number.rectTransform.anchoredPosition = new Vector2(53, 0);
            number.rectTransform.sizeDelta = new Vector2(42, Height);
            number.font = font;
            number.fontSize = 19;
            number.fontStyle = FontStyles.Bold | FontStyles.Italic;
            number.alignment = TextAlignmentOptions.Center;
            number.enableWordWrapping = false;
            number.raycastTarget = false;
            gauge._number = number;
            return gauge;
        }

        protected override void OnEnable()
        {
            base.OnEnable();
            RenderPipelineManager.beginCameraRendering += EnqueueGauge;
        }

        protected override void OnDisable()
        {
            RenderPipelineManager.beginCameraRendering -= EnqueueGauge;
            base.OnDisable();
        }

        protected override void OnDestroy()
        {
            _pass?.Dispose();
            base.OnDestroy();
        }

        private void EnqueueGauge(ScriptableRenderContext context, Camera camera)
        {
            if (camera != _worldCanvas.worldCamera || !camera.TryGetComponent<UniversalAdditionalCameraData>(out var data))
                return;
            data.scriptableRenderer?.EnqueuePass(_pass);
        }

        internal static Vector3 LockPoint(Vector3 feet, float halfHeight) =>
            feet + Vector3.up * (halfHeight * 1.3f);

        internal void Present(Camera camera, Vector3 feet, float halfHeight, float hp, float daze,
            bool stunned, bool locked, float ice, float electric, int active, ElementType lastElement)
        {
            Vector3 chest = LockPoint(feet, halfHeight);
            var point = camera.WorldToViewportPoint(chest);
            if (point.z <= camera.nearClipPlane || point.z >= camera.farClipPlane ||
                point.x < 0 || point.x > 1 || point.y < 0 || point.y > 1)
            {
                Hide();
                return;
            }

            if (_worldCanvas.worldCamera != camera) _worldCanvas.worldCamera = camera;
            float scale = MetresPerUnit * (locked ? 1f : .82f);
            var rotation = camera.transform.rotation;
            rectTransform.SetPositionAndRotation(chest - rotation * ((Vector3)Dot * scale), rotation);
            rectTransform.localScale = Vector3.one * scale;

            int percent = Mathf.Clamp(Mathf.RoundToInt(daze * 100f), 0, 100);
            if (_daze != percent) _number.SetText("{0}", percent);
            if (_stunned != stunned || _daze < 0) _number.color = stunned ? Stun : Gold;
            float ratio = lastElement switch
            {
                ElementType.Ice => Mathf.Clamp01(ice),
                ElementType.Electric => Mathf.Clamp01(electric),
                _ => 0f
            };
            if (lastElement is not (ElementType.Ice or ElementType.Electric or ElementType.Physical))
                lastElement = ElementType.None;
            // 异常触发时服务端清槽。新积蓄开始前保留满槽提示，环和读数共享一个百分数。
            bool full = ratio >= 1f || (ratio == 0f && active == (int)lastElement &&
                lastElement is ElementType.Ice or ElementType.Electric);
            int progress = full ? 100 : Mathf.Clamp(Mathf.RoundToInt(ratio * 100f), 0, 99);
            if (_element != lastElement || _progress != progress || _health != hp ||
                _daze != percent || _stunned != stunned || _locked != locked)
            {
                _element = lastElement;
                _progress = progress;
                _health = Mathf.Clamp01(hp);
                _daze = percent;
                _stunned = stunned;
                _locked = locked;
                SetVerticesDirty();
            }
            if (_readout) _readout.Present(lastElement, progress, ReadoutX);
            if (!gameObject.activeSelf) gameObject.SetActive(true);
        }

        internal void Hide()
        {
            if (gameObject.activeSelf) gameObject.SetActive(false);
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_locked)
            {
                Vector2 end = new Vector2(-76f, 0);
                Line(mesh, Dot, end, 3.6f, new Color32(18, 11, 7, 136));
                Line(mesh, Dot, end, 1.6f, Gold);
                Disc(mesh, Dot, 10, new Color32(255, 164, 0, 48));
                Disc(mesh, Dot, 7, Ink);
                Disc(mesh, Dot, 4, Gold);
                Disc(mesh, Dot + new Vector2(-.6f, .8f), 2, new Color32(255, 232, 133, 255));
            }

            // 斜切外壳、上层生命槽、下层失衡槽。填充宽度与数值独立于屏幕投影。
            Strip(mesh, -77, -15, 154, 28, 6, new Color32(0, 0, 0, 110));
            Strip(mesh, -77, -13, 154, 28, 6, Ink);
            Strip(mesh, -72, -9, 103, 20, 3, new Color32(41, 47, 56, 255));
            Strip(mesh, -72, -9, 103 * _health, 20, 3, new Color32(0, 240, 106, 255),
                Color32.Lerp(new Color32(0, 240, 106, 255), new Color32(202, 255, 32, 255), _health));
            Strip(mesh, -47, -12, 82, 13, 3, Ink);
            Strip(mesh, -43, -9, 74, 6, 2, new Color32(81, 79, 78, 255));
            Strip(mesh, -43, -9, 74 * (_daze / 100f), 6, 2, _stunned ? Stun : Gold,
                _stunned ? Gold : new Color32(255, 230, 41, 255));

            if (_element == ElementType.None) return;
            if (_readout) Strip(mesh, ReadoutX - 36, -13, 72, 28, 6, Ink);
            DrawSlot(mesh);
        }

        private void DrawSlot(VertexHelper mesh)
        {
            var center = new Vector2(94, 1);
            var color = _element == ElementType.Ice ? Ice : _element == ElementType.Electric ? Electric : Gold;
            Disc(mesh, center, 14, Ink);
            Disc(mesh, center, 10, _progress == 100 ? color : new Color32(32, 45, 62, 255));
            Ring(mesh, center, 12, _progress * .01f, color);
            var tint = _progress == 100 ? Ink : color;
            if (_element == ElementType.Physical)
            {
                // 尚无物理积蓄，仅显示空环和冲击符号。
                Line(mesh, center + new Vector2(-5, -5), center + new Vector2(3, 5), 2.5f, tint);
                Line(mesh, center + new Vector2(0, -5), center + new Vector2(5, 1), 2f, tint);
            }
            else if (_element == ElementType.Ice)
            {
                for (int i = 0; i < 3; i++)
                {
                    var spoke = new Vector2(Mathf.Sin(i * Mathf.PI / 3), Mathf.Cos(i * Mathf.PI / 3)) * 6;
                    Line(mesh, center - spoke, center + spoke, 2, tint);
                }
            }
            else
            {
                Line(mesh, center + new Vector2(2, 6), center + Vector2.left * 3, 2.5f, tint);
                Line(mesh, center + Vector2.left * 3, center + Vector2.right * 3, 2.5f, tint);
                Line(mesh, center + Vector2.right * 3, center + new Vector2(-2, -6), 2.5f, tint);
            }
        }

        private static void Ring(VertexHelper mesh, Vector2 center, float radius, float ratio, Color32 color)
        {
            var point = center + Vector2.up * radius;
            for (int i = 1; i <= Mathf.CeilToInt(32 * ratio); i++)
            {
                float angle = Mathf.Min(i / 32f, ratio) * 2 * Mathf.PI;
                var next = center + new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * radius;
                Line(mesh, point, next, 2.4f, color);
                point = next;
            }
        }

        private static void Line(VertexHelper mesh, Vector2 a, Vector2 b, float width, Color32 color)
        {
            Vector2 normal = Vector2.Perpendicular(b - a).normalized * (width * .5f);
            int i = mesh.currentVertCount;
            mesh.AddVert(a - normal, color, Vector2.zero);
            mesh.AddVert(a + normal, color, Vector2.zero);
            mesh.AddVert(b + normal, color, Vector2.zero);
            mesh.AddVert(b - normal, color, Vector2.zero);
            mesh.AddTriangle(i, i + 1, i + 2);
            mesh.AddTriangle(i, i + 2, i + 3);
        }

        private static void Disc(VertexHelper mesh, Vector2 center, float radius, Color32 color)
        {
            int start = mesh.currentVertCount;
            mesh.AddVert(center, color, Vector2.zero);
            const int segments = 24;
            for (int i = 0; i < segments; ++i)
            {
                float angle = i * (2f * Mathf.PI / segments);
                mesh.AddVert(center + new Vector2(Mathf.Cos(angle), Mathf.Sin(angle)) * radius,
                    color, Vector2.zero);
                mesh.AddTriangle(start, start + 1 + (i + 1) % segments, start + 1 + i);
            }
        }

        private static void Strip(VertexHelper mesh, float x, float y, float width, float height,
            float radius, Color32 left, Color32? right = null)
        {
            if (width <= 0f) return;
            radius = Mathf.Min(radius, width * .5f);
            int start = mesh.currentVertCount;
            const int steps = 4;
            for (int corner = 0; corner < 4; ++corner)
            {
                float cx = corner < 2 ? x + width - radius : x + radius;
                float cy = corner == 0 || corner == 3 ? y + radius : y + height - radius;
                for (int j = 0; j <= steps; ++j)
                {
                    float angle = (corner - 1 + j / (float)steps) * Mathf.PI * .5f;
                    float px = cx + Mathf.Cos(angle) * radius;
                    float py = cy + Mathf.Sin(angle) * radius;
                    var tint = right.HasValue ? Color32.Lerp(left, right.Value, (px - x) / width) : left;
                    int index = mesh.currentVertCount;
                    mesh.AddVert(new Vector2(px + py * .36f, py), tint, Vector2.zero);
                    if (index >= start + 2) mesh.AddTriangle(start, index, index - 1);
                }
            }
        }
    }
}
