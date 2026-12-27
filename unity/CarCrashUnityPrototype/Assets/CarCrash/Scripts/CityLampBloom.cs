using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // Add pools of warm light down the whole street with one shared mesh.
    // Real spotlights still illuminate nearby moving objects.
    internal sealed class CityLampBloom : IDisposable
    {
        private readonly List<Vector3> _vertices = new(640);
        private readonly List<Vector3> _uv = new(640);
        private readonly List<int> _triangles = new(960);
        private readonly Mesh _mesh;
        private readonly Material _material;
        private float _refresh;
        private Vector3 _center;

        public CityLampBloom()
        {
            var shader = Resources.Load<Shader>("BoulevardLamps");
            if (shader == null || !shader.isSupported) return;
            _mesh = new Mesh { name = "Boulevard illumination" };
            _mesh.MarkDynamic();
            _material = new Material(shader) { name = "Warm streetlight" };
        }

        public void Draw(Vector3 eye, List<BreakableCityProp> lamps)
        {
            if (_material == null) return;
            if (Time.unscaledTime >= _refresh || (_center-eye).sqrMagnitude > 100f)
            {
                _center = eye;
                _refresh = Time.unscaledTime + .12f;
                _vertices.Clear();
                _triangles.Clear();
                _uv.Clear();
                foreach (var lamp in lamps)
                {
                    if (lamp == null || lamp.Broken || !lamp.gameObject.activeInHierarchy) continue;
                    var pos = lamp.transform.position;
                    if ((pos-eye).sqrMagnitude > 178f * 178f) continue;
                    var x = CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, pos.x);
                    float inward = Mathf.Sign(x - pos.x);
                    var head = pos + new Vector3(2.15f * inward, 6.25f, 0);
                    Quad(head, true);
                    Quad(new Vector3(head.x + inward * 1.85f, .045f, pos.z), false);
                }
                _mesh.Clear();
                if (_vertices.Count > 0)
                {
                    _mesh.SetVertices(_vertices);
                    _mesh.SetUVs(0,_uv);
                    _mesh.SetTriangles(_triangles,0);
                    var bounds = _mesh.bounds;
                    bounds.Expand(6f);
                    _mesh.bounds = bounds;
                }
            }
            if (_vertices.Count == 0) return;
            var state = new RenderParams(_material)
            {
                shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false,
                lightProbeUsage = LightProbeUsage.Off,
                reflectionProbeUsage = ReflectionProbeUsage.Off
            };
            Graphics.RenderMesh(state, _mesh, 0, Matrix4x4.identity);
        }

        private void Quad(Vector3 center, bool bulb)
        {
            var n = _vertices.Count;
            for (var i=0; i<4; i++)
            {
                float x = i == 0 || i == 3 ? -1 : 1;
                float y = i < 2 ? -1 : 1;
                _vertices.Add(bulb ? center : center + new Vector3(x * 5.65f, 0, y * 7.7f));
                _uv.Add(new Vector3(x,y,bulb ? 1 : 0));
            }
            _triangles.Add(n);
            _triangles.Add(n+1);
            _triangles.Add(n+2);
            _triangles.Add(n);
            _triangles.Add(n+2);
            _triangles.Add(n+3);
        }

        public void Dispose()
        {
            if (_mesh != null) UnityEngine.Object.Destroy(_mesh);
            if (_material != null) UnityEngine.Object.Destroy(_material);
        }
    }
}
