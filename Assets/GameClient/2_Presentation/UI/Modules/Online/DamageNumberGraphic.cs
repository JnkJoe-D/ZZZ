using System;
using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    /// <summary>常驻联机 HUD 的跳字层。每次命中借用一条记录，所有活动数字共用一个网格。</summary>
    internal sealed class DamageNumberGraphic : MaskableGraphic
    {
        private const int Capacity = 24;
        private const float Lifetime = .69f;

        private sealed class Group
        {
            public readonly int[] Digits = new int[12];
            public readonly float[] Centers = new float[12];
            public int Count, Seed;
            public float Born, Step, Width, Scale;
            public DamageNumberAtlas.Face Face;
            public DamageNumberAtlas.Glyph Title;
            public bool Local;
            public Vector3 Anchor;
        }

        private readonly Group[] _pool = new Group[Capacity];
        private int _count, _nextSeed;
        private Camera _camera;
        private DamageNumberAtlas _atlas;
        internal DamageNumberAtlas Atlas => _atlas;
        private float _now;
        public override Texture mainTexture => _atlas?.Texture ?? Texture2D.whiteTexture;

        internal static DamageNumberGraphic Create(Transform parent, Texture2D texture, TextAsset metrics)
        {
            var atlas = DamageNumberAtlas.Load(texture, metrics);
            if (atlas == null)
            {
                Debug.LogWarning("伤害数字图集或字距表无效，已关闭跳字。");
                return null;
            }
            var root = new GameObject("Damage Numbers", typeof(RectTransform), typeof(CanvasRenderer));
            root.SetActive(false);
            root.layer = parent.gameObject.layer;
            var rect = (RectTransform)root.transform;
            rect.SetParent(parent, false);
            rect.SetAsFirstSibling();
            rect.anchorMin = Vector2.zero;
            rect.anchorMax = Vector2.one;
            rect.sizeDelta = rect.anchoredPosition = Vector2.zero;
            var layer = root.AddComponent<DamageNumberGraphic>();
            layer.raycastTarget = false;
            layer.maskable = false;
            layer._atlas = atlas;
            for (int i = 0; i < Capacity; i++) layer._pool[i] = new Group();
            root.SetActive(true);
            return layer;
        }

        internal void Show(Vector3 anchor, float amount, bool local, float now,
            cfg.ZZZ.ElementType element = cfg.ZZZ.ElementType.None, bool critical = false, DamageTitle title = DamageTitle.None)
        {
            if (!isActiveAndEnabled || !(amount > 0) || float.IsInfinity(amount)) return;
            ReleaseExpired(now, true);
            if (_count == Capacity)
            {
                // 满载时优先回收最早的远端反馈，远端命中不能挤掉本机占满的字组。
                int index = 0;
                while (index < _count && _pool[index].Local) index++;
                if (index == _count && !local) return;
                Release(index == _count ? 0 : index);
            }

            // 轮换 24 条紧凑轨迹。池中仍在使用的种子不重复，同帧同值也会有位置差。
            int occupied = 0;
            for (int i = 0; i < _count; i++) occupied |= 1 << _pool[i].Seed;
            while ((occupied & (1 << _nextSeed)) != 0) _nextSeed = (_nextSeed + 1) % Capacity;
            var group = _pool[_count++];
            group.Seed = _nextSeed;
            _nextSeed = (_nextSeed + 1) % Capacity;
            group.Anchor = anchor;
            group.Local = local;
            group.Born = now;

            // 仅在排版时四舍五入，正伤害最少显示 1。不为每次命中分配字符串。
            int value = amount >= int.MaxValue ? int.MaxValue : Mathf.Max(1, Mathf.FloorToInt(amount + .5f));
            group.Count = 0;
            do
            {
                group.Digits[group.Count++] = value % 10;
                value /= 10;
            } while (value != 0);
            Array.Reverse(group.Digits, 0, group.Count);
            group.Face = _atlas.Select(element);
            group.Title = _atlas.Title(title);
            group.Scale = critical ? _atlas.CriticalScale : _atlas.Scale;
            if (critical)
            {
                group.Digits[group.Count++] = 10;
                group.Digits[group.Count++] = 10;
            }
            group.Step = Mathf.Min(.045f, .16f / Mathf.Max(1, group.Count - 1));
            float pen = 0;
            for (int i = 0; i < group.Count; i++)
            {
                var glyph = group.Face.Glyphs[group.Digits[i]];
                group.Centers[i] = pen + glyph.body.w * .5f;
                if (i + 1 < group.Count) pen += glyph.advance[group.Digits[i + 1]];
                else group.Width = pen + glyph.body.w;
            }
        }

        private void Release(int index)
        {
            var free = _pool[index];
            --_count;
            if (index < _count) Array.Copy(_pool, index + 1, _pool, index, _count - index);
            _pool[_count] = free;
        }

        private void ReleaseExpired(float now, bool allowRemote)
        {
            for (int i = _count - 1; i >= 0; --i)
            {
                var hit = _pool[i];
                if ((!allowRemote && !hit.Local) || now - hit.Born >= Lifetime + (hit.Count - 1) * hit.Step)
                    Release(i);
            }
        }

        // 宿主在 preWillRenderCanvases 传入最终相机。按绝对时间采样，重复刷新不推进寿命。
        internal void Present(Camera camera, float now, bool allowRemote)
        {
            if (_count == 0) return;
            if (!camera || !camera.isActiveAndEnabled)
            {
                Clear();
                return;
            }
            _camera = camera;
            _now = now;
            ReleaseExpired(now, allowRemote);
            SetVerticesDirty();
        }

        internal void Clear()
        {
            if (_count != 0) SetVerticesDirty();
            _count = _nextSeed = 0;
            _camera = null;
        }

        protected override void OnDisable()
        {
            Clear();
            base.OnDisable();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (!_camera || _count == 0) return;
            var bounds = rectTransform.rect;
            float scale = Mathf.Min(bounds.width / 1920f, bounds.height / 1080f);
            if (scale <= 0) return;
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < _count; i++)
            {
                var group = _pool[i];
                if (group.Local != (pass == 1)) continue;
                var point = _camera.WorldToViewportPoint(group.Anchor);
                if (point.z < _camera.nearClipPlane || point.z > _camera.farClipPlane ||
                    point.x < 0 || point.x > 1 || point.y < 0 || point.y > 1) continue;
                var screen = Rect.NormalizedToPoint(_camera.rect, point);
                var center = Rect.NormalizedToPoint(bounds, screen);
                float age = _now - group.Born;
                float unit = group.Scale * scale * (group.Local ? 1f : .86f);
                float titleUnit = _atlas.TitleScale * scale * (group.Local ? 1f : .86f);
                float width = Mathf.Max(group.Width * unit, (group.Title?.body.w ?? 0) * titleUnit);
                // 先把整簇移入安全区，再应用局部偏移，避免屏幕边界把不同字组压到同一点。
                float margin = Mathf.Min(bounds.width * .5f, width * .5f + 116f * scale);
                center.x = Mathf.Clamp(center.x, bounds.xMin + margin, bounds.xMax - margin);
                center.y = Mathf.Clamp(center.y, bounds.yMin + 116f * scale, bounds.yMax - 250f * scale);
                center += BubbleOffset(group.Seed, age) * scale;
                DrawGroup(mesh, group, center, unit, age);
                if (group.Title != null)
                {
                    // 标题使用自己的字高和双叹号，数字只服从独立的暴击标记。
                    float t = Mathf.Max(0, age - (group.Count - 1) * group.Step);
                    var frame = Sample(t);
                    frame.x = Mathf.Min(1.1f, frame.x);
                    frame.y = Mathf.Min(1.1f, frame.y);
                    // 数字初始峰值约为稳定高度的两倍，标题在放大阶段多留间距。
                    float lift = Mathf.Lerp(68f, 50f, Mathf.Clamp01(t / .18f));
                    float y = center.y + lift * scale * (group.Local ? 1f : .86f);
                    DrawGlyph(mesh, group, group.Title.edge, true, center.x, y, titleUnit, frame);
                    DrawGlyph(mesh, group, group.Title.body, false, center.x, y, titleUnit, frame);
                }
            }
        }

        // 1080p 设计坐标。每 12 击中连续 3 击落在下沿，其余在上宽下窄的抛物线内上浮。
        internal static Vector2 BubbleOffset(int seed, float age)
        {
            int slot = seed % 12;
            float u = Mathf.Repeat(.28f + seed * .618034f, 1f) * 2f - 1f;
            float t = Mathf.Clamp01(age / Lifetime);
            float rise = t * (2f - t);
            if (slot >= 9)
            {
                float side = seed < 12 ? 1f : -1f;
                return new Vector2(side * (51f + u * 24f + rise * 8f), -58f + (slot - 9) * 12f + 24f * rise);
            }
            float height = 3f + (seed * 5 % 9) * 7f + 62f * rise;
            return new Vector2(u * Mathf.Sqrt(48f * (height + 24f)), height);
        }

        private void DrawGroup(VertexHelper mesh, Group group, Vector2 center, float unit, float age)
        {
            // 整串黑边先画，避免后一位黑边遮住前一位字面。
            for (int pass = 0; pass < 2; pass++)
            for (int i = 0; i < group.Count; i++)
            {
                float t = age - i * group.Step;
                if (t < 0 || t >= Lifetime) continue;
                var glyph = group.Face.Glyphs[group.Digits[i]];
                var frame = Sample(t);
                var rect = pass == 0 ? glyph.edge : glyph.body;
                float x = center.x + (group.Centers[i] - group.Width * .5f) * unit;
                DrawGlyph(mesh, group, rect, pass == 0, x, center.y, unit, frame);
            }
        }

        private static void DrawGlyph(VertexHelper mesh, Group group, DamageNumberAtlas.Slice rect,
            bool edge, float x, float y, float unit, Vector3 frame)
        {
            float w = rect.w * .5f * unit * frame.x;
            float h = rect.h * .5f * unit * frame.y;
            Color32 top = edge ? (Color32)Color.black : group.Face.Top;
            Color32 bottom = edge ? (Color32)Color.black : group.Face.Bottom;
            top.a = bottom.a = (byte)(frame.z * (group.Local ? 255 : 186));
            int v = mesh.currentVertCount;
            mesh.AddVert(new Vector3(x-w, y-h), bottom, new Vector2(rect.UV.xMin, rect.UV.yMin));
            mesh.AddVert(new Vector3(x-w, y+h), top, new Vector2(rect.UV.xMin, rect.UV.yMax));
            mesh.AddVert(new Vector3(x+w, y+h), top, new Vector2(rect.UV.xMax, rect.UV.yMax));
            mesh.AddVert(new Vector3(x+w, y-h), bottom, new Vector2(rect.UV.xMax, rect.UV.yMin));
            mesh.AddTriangle(v, v+1, v+2);
            mesh.AddTriangle(v+2, v+3, v);
        }

        // x/y 是单字缩放，z 是透明度。放大、压扁、回弹，再依次缩淡。
        private static Vector3 Sample(float t)
        {
            var peak = new Vector3(1.85f, 1.90f, 1);
            var squash = new Vector3(1.12f, .72f, 1);
            var rebound = new Vector3(.94f, 1.12f, 1);
            if (t < .04f) return Vector3.Lerp(new Vector3(1.85f, 1.85f, .25f), peak, t / .04f);
            if (t < .13f) return Vector3.Lerp(peak, squash, (t - .04f) / .09f);
            if (t < .21f) return Vector3.Lerp(squash, rebound, (t - .13f) / .08f);
            if (t < .31f) return Vector3.Lerp(rebound, Vector3.one, (t - .21f) / .1f);
            if (t < .60f) return Vector3.one;
            return Vector3.Lerp(Vector3.one, new Vector3(.35f, .35f, 0), (t - .60f) / (Lifetime - .60f));
        }
    }
}
