using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // Ground paint follows the attacker's chosen line, even after the driver dodges.
    [RequireComponent(typeof(MeshRenderer), typeof(MeshFilter))]
    internal sealed class PatrolLaneWarning : MonoBehaviour
    {
        private const float Rail = 1.78f;
        private const float Spacing = 3.85f;
        private const int Arrows = 6;
        // Two sides, each with three segments of three strips and three strips per arrow.
        private const int Quads = 2 * (3 * 3 + Arrows * 3);
        private readonly Vector3[] _points = new Vector3[Quads * 4];
        private readonly Color32[] _colors = new Color32[Quads * 4];
        private MeshRenderer _renderer;
        private Material _paint;
        private Mesh _mesh;
        private int _cursor;
        private float _travel;

        private void Awake()
        {
            _renderer = GetComponent<MeshRenderer>();
            _renderer.enabled = false;
            var shader = Shader.Find("CarCrash/ImpactParticle");
            if (shader == null || !shader.isSupported) return;

            _paint = new Material(shader) { name = "Ram warning paint", renderQueue = 2996 };
            _renderer.sharedMaterial = _paint;
            _renderer.shadowCastingMode = ShadowCastingMode.Off;
            _renderer.receiveShadows = false;
            _renderer.lightProbeUsage = LightProbeUsage.Off;
            _renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;

            // The center of the existing particle shader is solid. Drive all
            // gradients through vertex alpha, keeping the entire lane in one draw.
            var uv = new Vector2[_points.Length];
            var indices = new int[Quads * 6];
            for (int i = 0; i < uv.Length; i++) uv[i] = new Vector2(.5f, .5f);
            for (int i = 0; i < Quads; i++)
            {
                int p = 4 * i, t = 6 * i;
                indices[t] = p;
                indices[t + 1] = indices[t + 3] = p + 1;
                indices[t + 2] = indices[t + 5] = p + 2;
                indices[t + 4] = p + 3;
            }
            _mesh = new Mesh { name = "Police approach lane" };
            _mesh.MarkDynamic();
            _mesh.vertices = _points;
            _mesh.uv = uv;
            _mesh.triangles = indices;
            _mesh.bounds = new Bounds(Vector3.zero, new Vector3(4f, .2f, 28f));
            GetComponent<MeshFilter>().sharedMesh = _mesh;
        }

        internal void Show(Vector3 laneAtPlayer, Vector3 heading, float windupProgress, bool committed)
        {
            if (_paint == null) return;
            heading.y = 0;
            if (heading.sqrMagnitude < .01f) { Hide(); return; }
            laneAtPlayer.y += .016f;
            transform.SetPositionAndRotation(laneAtPlayer, Quaternion.LookRotation(heading));

            var urgency = committed ? 1f : Mathf.Clamp01(windupProgress);
            _travel = Mathf.Repeat(_travel + Time.deltaTime * (committed ? 7f : 2.8f + 2f * urgency), Spacing);
            // Linear colors. A dark keyline remains visible on sunlit, wet asphalt.
            var coral = new Color(1f, .18f - .13f * urgency, .048f, .78f + .18f * urgency);
            var edge = new Color(1f, .56f, .31f, .6f + .36f * urgency);
            var shadow = new Color(.04f, .006f, .01f, .64f);
            _cursor = 0;
            for (int sign = -1; sign <= 1; sign += 2)
            {
                float x = Rail * sign;
                Border(x, -11, -6, 0, 1, coral, shadow);
                Border(x, -6, 5, 1, 1, coral, shadow);
                Border(x, 5, 10, 1, 0, coral, shadow);
                for (int i = 0; i < Arrows; i++)
                {
                    float tip = (i - Arrows / 2) * Spacing + _travel;
                    float fade = Mathf.Clamp01((10.5f - Mathf.Abs(tip)) * .3f);
                    float wing = sign * 1.23f;
                    Strip(0, tip + .12f, wing * 1.06f, tip - 1.08f, .75f, shadow, fade, fade);
                    Strip(0, tip, wing, tip - 1.13f, .48f, coral, fade, fade * .86f);
                    Strip(0, tip, wing, tip - 1.13f, .12f, edge, fade, 0);
                }
            }
            _mesh.SetVertices(_points, 0, _cursor, MeshUpdateFlags.DontRecalculateBounds);
            _mesh.colors32 = _colors;
            _renderer.enabled = true;
        }

        private void Border(float x, float z0, float z1, float start, float end, Color tint, Color shadow)
        {
            float inset = Mathf.Sign(x);
            RailStrip(x - inset * .4f, x, z0, z1, tint, start, end, 0, .33f);
            RailStrip(x - inset * .095f, x + inset * .095f, z0, z1, shadow, start, end, 1, 1);
            RailStrip(x - inset * .045f, x + inset * .045f, z0, z1, tint, start, end, 1, 1);
        }

        private void RailStrip(float x0, float x1, float z0, float z1, Color tint, float a, float b, float l, float r)
        {
            Point(x0, z0, tint, a * l);
            Point(x1, z0, tint, a * r);
            Point(x0, z1, tint, b * l);
            Point(x1, z1, tint, b * r);
        }

        private void Strip(float x0, float z0, float x1, float z1, float width, Color tint, float a, float b)
        {
            Point(x0, z0, tint, a);
            Point(x0, z0 - width, tint, a);
            Point(x1, z1, tint, b);
            Point(x1, z1 - width, tint, b);
        }

        private void Point(float x, float z, Color tint, float opacity)
        {
            tint.a *= opacity;
            _points[_cursor] = new Vector3(x, 0f, z);
            _colors[_cursor++] = tint;
        }

        internal void Hide()
        {
            _renderer.enabled = false;
            _travel = 0f;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_paint != null) Destroy(_paint);
        }
    }
}
