using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    internal sealed class GarageStatMeter : MaskableGraphic
    {
        private const int Segments = 12;
        private float _progress;

        private float? _pin;

        public void SetValue(float value, float? pinned)
        {
            var progress = Mathf.Clamp01(value);
            if (Mathf.Approximately(progress, _progress) && pinned == _pin) return;
            _pin = pinned;
            _progress = progress;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            var rect = GetPixelAdjustedRect();
            var stride = rect.width / Segments;
            var width = Mathf.Max(0f, stride - 2f);
            var track = new Color32(65, 91, 98, 255);
            for (var i = 0; i < Segments; i++)
            {
                var left = rect.xMin + i * stride;
                AddSegment(mesh, left, width, rect, track);
                var fill = Mathf.Clamp01(_progress * Segments - i);
                if (fill > 0f) AddSegment(mesh, left, width * fill, rect, color);
            }
            if (_pin.HasValue)
            {
                var x = rect.xMin + Mathf.Clamp01(_pin.Value) * rect.width;
                rect.yMin -= 3;
                rect.yMax += 3;
                AddSegment(mesh, x - 3f, 6f, rect, CoastalHudTheme.Ink);
                AddSegment(mesh, x - 1.5f, 3f, rect, Color.white);
            }
        }

        private static void AddSegment(VertexHelper mesh, float x, float width, Rect rect, Color32 tint)
        {
            var start = mesh.currentVertCount;
            var angle = Mathf.Min(1.8f, width * .4f);
            mesh.AddVert(new Vector2(x, rect.yMin), tint, Vector2.zero);
            mesh.AddVert(new Vector2(x + width - angle, rect.yMin), tint, Vector2.zero);
            mesh.AddVert(new Vector2(x + width, rect.yMax), tint, Vector2.zero);
            mesh.AddVert(new Vector2(x + angle, rect.yMax), tint, Vector2.zero);
            mesh.AddTriangle(start, start + 1, start + 2);
            mesh.AddTriangle(start + 2, start + 3, start);
        }
    }
}
