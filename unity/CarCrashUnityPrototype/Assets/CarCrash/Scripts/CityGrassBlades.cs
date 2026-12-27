using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CarCrash
{
    // Keep the whole city at one byte per square metre. Only the nearby tufts
    // use geometry, sharing one small mesh and a fixed instance buffer.
    internal sealed class CityGrassBlades : IDisposable
    {
        private const int Width = (int)(CityRoadNetwork.MaxX - CityRoadNetwork.MinX);
        private const int Length = (int)(CityRoadNetwork.MaxZ - CityRoadNetwork.MinZ);
        private const int Range = 18;
        private const byte Verge = 1, Lawn = 2;
        private readonly byte[] _cells;
        private readonly Matrix4x4[] _transforms = new Matrix4x4[250];
        private readonly Matrix4x4[] _close = new Matrix4x4[250];
        private readonly Mesh _patch;
        private readonly Material _grass;
        private Camera _camera;
        private float _vergeY, _lawnY;

        public CityGrassBlades(Transform city)
        {
            if (!SystemInfo.supportsInstancing) return;
            var shader = Resources.Load<Shader>("CityGrassBlades");
            if (shader == null || !shader.isSupported) return;
            _cells = new byte[Width * Length];
            var surfaces = city.GetComponentsInChildren<MeshCollider>();
            // The rendered surfaces are baked into batches, but their original
            // colliders still give us exact sidewalk, road and lawn footprints.
            foreach (var surface in surfaces)
                if (surface.name == "District ground")
                {
                    _vergeY = surface.bounds.max.y;
                    Paint(surface.bounds, Verge);
                }
            foreach (var surface in surfaces)
                if (surface.bounds.min.y > _vergeY && surface.bounds.min.y < .3f)
                    Paint(surface.bounds, 0);
            foreach (var surface in surfaces)
                if (surface.name is "Paloma park lawn" or "Motor park grass infield")
                {
                    _lawnY = surface.bounds.max.y;
                    Paint(surface.bounds, Lawn);
                }

            // Keep the fountain, benches, shop interiors and building plots free.
            foreach (var box in city.GetComponentsInChildren<BoxCollider>())
            {
                if (box.isTrigger || box.attachedRigidbody != null) continue;
                var bounds = box.bounds;
                if (bounds.min.y <= .5f && bounds.max.y >= 0f) Paint(bounds, 0);
            }
            // Apex's two stunt decks only appear after entering Free Drive.
            Paint(new Bounds(new Vector3(-216, 0, 541.5f), new Vector3(6, 1, 11)), 0);
            Paint(new Bounds(new Vector3(-196, 0, 566.5f), new Vector3(5, 1, 11)), 0);
            _patch = BuildPatch();
            _grass = new Material(shader) { name = "Curbside meadow", enableInstancing = true };
        }

        private void Paint(Bounds area, byte type)
        {
            // Cover any part of a paved cell, but only plant full cells of grass.
            var min = area.min;
            var max = area.max;
            int Lower(float value) => type == 0 ? Mathf.FloorToInt(value) : Mathf.CeilToInt(value);
            int Upper(float value) => type == 0 ? Mathf.CeilToInt(value) : Mathf.FloorToInt(value);
            var x0 = Mathf.Clamp(Lower(min.x - CityRoadNetwork.MinX), 0, Width);
            var x1 = Mathf.Clamp(Upper(max.x - CityRoadNetwork.MinX), 0, Width);
            var z0 = Mathf.Clamp(Lower(min.z - CityRoadNetwork.MinZ), 0, Length);
            var z1 = Mathf.Clamp(Upper(max.z - CityRoadNetwork.MinZ), 0, Length);
            if (x0 >= x1) return;
            for (int z = z0; z < z1; z++) Array.Fill(_cells, type, z * Width + x0, x1 - x0);
        }

        public void Draw()
        {
            if (_grass == null) return;
            if (_camera == null) _camera = Camera.main;
            if (_camera == null) return;
            var view = _camera.transform;
            var eye = view.position;
            if (Mathf.Abs(eye.y) > Range) return;
            var forward = view.forward;
            var right = view.right;
            var up = view.up;
            float slope = Mathf.Tan(_camera.fieldOfView * Mathf.Deg2Rad * .5f);
            float span = slope * _camera.aspect;
            var x0 = Mathf.FloorToInt(eye.x - CityRoadNetwork.MinX);
            var z0 = Mathf.FloorToInt(eye.z - CityRoadNetwork.MinZ);
            var draw = new RenderParams(_grass)
            {
                worldBounds = new Bounds(new Vector3(eye.x, 0, eye.z), new Vector3(38, 1, 38)),
                shadowCastingMode = ShadowCastingMode.Off, receiveShadows = true,
                lightProbeUsage = LightProbeUsage.Off
            };
            int count = 0, detail = 0;
            for (int z = Mathf.Max(0, z0 - Range); z <= Mathf.Min(Length - 1, z0 + Range); z++)
            for (int x = Mathf.Max(0, x0 - Range); x <= Mathf.Min(Width - 1, x0 + Range); x++)
            {
                var surface = _cells[z * Width + x];
                if (surface == 0) continue;
                bool lawn = surface == Lawn;
                var root = new Vector3(x + CityRoadNetwork.MinX + .5f, lawn ? _lawnY : _vergeY, z + CityRoadNetwork.MinZ + .5f);
                var delta = root - eye;
                float distance = delta.sqrMagnitude;
                if (distance > Range * Range) continue;
                // Cull whole tiles before submitting instances. The extra metre
                // keeps edge blades visible as the chase camera banks and turns.
                float depth = Vector3.Dot(forward, delta) + 1.2f;
                if (depth < 0 || Mathf.Abs(Vector3.Dot(right, delta)) > depth * span + 1.2f ||
                    Mathf.Abs(Vector3.Dot(up, delta)) > depth * slope + 1.2f) continue;
                uint seed = unchecked((uint)(x * 73856093 ^ z * 19349663));
                seed ^= seed >> 13;
                var turn = Quaternion.Euler(0, (seed & 3) * 90f, 0);
                // Keep mown edges short alongside paths and buildings. The
                // per-blade shader adds continuous variation across tile seams.
                int index = z * Width + x;
                bool edge = x == 0 || z == 0 || x == Width - 1 || z == Length - 1 ||
                    _cells[index-1] == 0 || _cells[index+1] == 0 ||
                    _cells[index-Width] == 0 || _cells[index+Width] == 0;
                float height = ((lawn ? .74f : 1.02f) + (seed >> 3 & 255) * .00065f) * (edge ? .72f : 1f);
                var matrix = Matrix4x4.TRS(root, turn, new Vector3(1, height, 1));
                if (distance < 9 * 9)
                {
                    _close[detail++] = matrix;
                    if (detail == _close.Length)
                    {
                        Graphics.RenderMeshInstanced(draw, _patch, 1, _close, detail);
                        detail = 0;
                    }
                }
                _transforms[count++] = matrix;
                if (count == _transforms.Length)
                {
                    Graphics.RenderMeshInstanced(draw, _patch, 0, _transforms, count);
                    count = 0;
                }
            }
            if (count > 0) Graphics.RenderMeshInstanced(draw, _patch, 0, _transforms, count);
            if (detail > 0) Graphics.RenderMeshInstanced(draw, _patch, 1, _close, detail);
        }

        private static Mesh BuildPatch()
        {
            var rng = new System.Random(17091);
            float Sample() => (float)rng.NextDouble();
            var vertices = new List<Vector3>(1300);
            var normals = new List<Vector3>(1300);
            var colors = new List<Color32>(1300);
            var linear = QualitySettings.activeColorSpace == ColorSpace.Linear;
            Color Diffuse(byte r, byte g, byte b)
            {
                Color c = new Color32(r, g, b, 255);
                return linear ? c.linear : c;
            }

            var root = Diffuse(48, 67, 35);
            var leaf = Diffuse(104, 133, 70);
            var straw = Diffuse(149, 141, 83);
            List<int> Layer(int side, bool close)
            {
                var indices = new List<int>(side * side * 4);
                for (int j = 0; j < side; j++)
                for (int i = 0; i < side; i++)
                {
                    var x = (i + Sample()) / side;
                    var z = (j + Sample()) / side;
                    if (close)
                    {
                        // Draw several nearby leaves towards the same tuft,
                        // with a few loose stems in the spaces between them.
                        int groups = (side + 1) / 2;
                        float pull = .2f + .57f * Sample();
                        x = Mathf.Lerp(x, (i/2 + .5f + .21f * Mathf.Sin(j/2 * 5f + i/2 * 7f)) / groups, pull);
                        z = Mathf.Lerp(z, (j/2 + .5f + .21f * Mathf.Cos(j/2 * 3f + i/2 * 8f)) / groups, pull);
                    }
                    var pos = new Vector3(x - .5f, -.003f, z - .5f);
                    // Clusters share a loose prevailing direction without meeting
                    // in rigid fans. The taller blades arc above the clipped turf.
                    var sweep = Mathf.Sin(pos.x * 12 + Mathf.Sin(pos.z * 9) * 2);
                    var angle = sweep * 1.9f + (Sample() - .5f) * 4.8f;
                    var lean = new Vector3(Mathf.Sin(angle), 0, Mathf.Cos(angle));
                    var across = Vector3.Cross(lean, Vector3.up) * (.003f + .005f * Sample());
                    var normal = (Vector3.up + lean * .21f).normalized;
                    float height = (.039f + Sample() * .067f) * (1 + .19f * sweep);
                    float bend = (.10f + Sample() * .64f) * height;
                    var top = pos + Vector3.up * height + lean * bend;
                    var tint = .74f + Sample() * .40f;
                    var dark = root * tint;
                    var light = (Sample() < .045f ? straw : leaf) * (tint * (.85f + Sample() * .26f));
                    // Alpha selects the draw distance, not transparency.
                    dark.a = light.a = close ? 0 : 1;
                    var n = vertices.Count;
                    vertices.Add(pos - across);
                    vertices.Add(pos + across);
                    colors.Add(dark);
                    colors.Add(dark);
                    if (close && height > .086f && bend > .035f)
                    {
                        var mid = pos + Vector3.up * (height * .64f) + lean * (bend * .22f);
                        vertices.Add(mid - across * .65f);
                        vertices.Add(mid + across * .65f);
                        var tintMid = Color.Lerp(dark, light, .6f);
                        colors.Add(tintMid);
                        colors.Add(tintMid);
                        indices.Add(n); indices.Add(n + 1); indices.Add(n + 2);
                        indices.Add(n + 1); indices.Add(n + 3); indices.Add(n + 2);
                        n += 2;
                    }
                    vertices.Add(top);
                    colors.Add(light);
                    while (normals.Count < vertices.Count) normals.Add(normal);
                    indices.Add(n); indices.Add(n + 1); indices.Add(n + 2);
                }
                return indices;
            }
            var general = Layer(9, false);
            var detail = Layer(17, true);
            var patch = new Mesh { name = "Windblown turf", subMeshCount = 2 };
            patch.SetVertices(vertices);
            patch.SetNormals(normals);
            patch.SetColors(colors);
            patch.SetTriangles(general, 0);
            patch.SetTriangles(detail, 1);
            patch.UploadMeshData(true);
            return patch;
        }

        public void Dispose()
        {
            if (_patch != null) Object.Destroy(_patch);
            if (_grass != null) Object.Destroy(_grass);
        }
    }
}
