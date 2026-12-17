using UnityEngine;
using UnityEngine.UI;

namespace Game.UI
{
    // 使用 Image 原有四个顶点着色，整排共用图集和默认 UI 材质。
    [RequireComponent(typeof(Image))]
    public sealed class DecibelInk : BaseMeshEffect
    {
        private Color32 _start = Color.white, _end = Color.white;
        private bool _vertical;

        private static bool Same(Color32 a, Color32 b) =>
            a.r == b.r && a.g == b.g && a.b == b.b && a.a == b.a;

        public void SetGradient(Color32 start, Color32 end, bool vertical)
        {
            if (Same(_start, start) && Same(_end, end) && vertical == _vertical) return;
            _start = start;
            _end = end;
            _vertical = vertical;
            graphic.SetVerticesDirty();
        }

        public override void ModifyMesh(VertexHelper vertices)
        {
            if (!IsActive()) return;
            var rect = graphic.rectTransform.rect;
            var vertex = default(UIVertex);
            for (int i = 0; i < vertices.currentVertCount; ++i)
            {
                vertices.PopulateUIVertex(ref vertex, i);
                float t = _vertical ? Mathf.InverseLerp(rect.yMax, rect.yMin, vertex.position.y)
                                    : Mathf.InverseLerp(rect.xMin, rect.xMax, vertex.position.x);
                vertex.color = Color32.Lerp(_start, _end, t);
                vertices.SetUIVertex(vertex, i);
            }
        }
    }
}
