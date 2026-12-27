using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

namespace CarCrash
{
    // Keep nearby traffic and walkers grounded when the mobile shadow cascade
    // ends. One dynamic draw, with no extra lights, colliders or render cameras.
    internal sealed class StreetContactShade : IDisposable
    {
        private readonly Mesh _mesh;
        private readonly Material _surface;
        private readonly List<Vector3> _points = new(512), _coords = new(512);
        private readonly List<int> _triangles = new(768);
        private readonly List<(MovingTrafficObstacle driver, Vector3 size, Vector3 center)> _traffic = new();
        private readonly CityPedestrian[] _people;
        private readonly CityLeashedDog[] _dogs;
        private Vector3 _eye;

        internal StreetContactShade()
        {
            var shader = Resources.Load<Shader>("ContactShade");
            if (shader == null || !shader.isSupported) return;
            _surface = new Material(shader) { name = "Ground contact" };
            _mesh = new Mesh { name = "Street contact" };
            _mesh.MarkDynamic();
            _people = Object.FindObjectsByType<CityPedestrian>(FindObjectsSortMode.None);
            _dogs = Object.FindObjectsByType<CityLeashedDog>(FindObjectsSortMode.None);
            foreach (var car in Object.FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None))
                RegisterTraffic(car);
        }

        internal void RegisterTraffic(MovingTrafficObstacle car)
        {
            if (car.TryGetComponent<BoxCollider>(out var hull)) _traffic.Add((car, hull.size, hull.center));
        }

        private float Proximity(Vector3 point)
        {
            return 1f - Mathf.InverseLerp(24*24,54*54,(point-_eye).sqrMagnitude);
        }

        internal void Draw(Vector3 observer)
        {
            if (_surface == null) return;
            _eye = observer;
            _points.Clear();
            _coords.Clear();
            _triangles.Clear();
            foreach (var (car,size,center) in _traffic)
            {
                if (car == null || !car.isActiveAndEnabled || car.IsReleased) continue;
                var t = car.transform;
                var pos = t.TransformPoint(center);
                var fade = Proximity(pos);
                if (fade <= 0f) continue;
                pos.y = .032f;
                var across = t.right * size.x;
                var along = t.forward * size.z;
                Patch(pos,across*.87f,along*.73f,fade*.42f);
                for (int tire=0;tire<4;tire++)
                {
                    var ground = pos + across*(tire%2 == 0 ? -.46f : .46f) + along*(tire<2 ? -.33f : .33f);
                    Patch(ground,across*.185f,along*.13f,fade*.56f);
                }
            }
            foreach (var p in _people)
            {
                if (p == null || !p.isActiveAndEnabled || p.IsDown) continue;
                var t = p.transform;
                var pos = t.position;
                var fade = Proximity(pos);
                if (fade <= 0 || Mathf.Abs(pos.y-.15f) > .04f) continue;
                pos.y = .157f;
                Patch(pos,t.right*.41f,t.forward*.61f,fade*.26f);
                if ((_eye - pos).sqrMagnitude < 25f * 25f)
                {
                    Shoe(p.LeftFoot, t, fade);
                    Shoe(p.RightFoot, t, fade);
                }
            }
            foreach (var dog in _dogs)
            {
                if (dog == null || !dog.isActiveAndEnabled) continue;
                var t = dog.transform;
                var pos = t.position;
                var fade = Proximity(pos);
                if (fade <= 0 || Mathf.Abs(pos.y-.15f) > .04f) continue;
                pos.y = .157f;
                Patch(pos,t.right*.32f,t.forward*.59f,fade*.46f);
            }
            if (_points.Count == 0) return;
            _mesh.Clear();
            _mesh.SetVertices(_points);
            _mesh.SetUVs(0,_coords);
            _mesh.SetTriangles(_triangles,0);
            var draw = new RenderParams(_surface) { shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false, lightProbeUsage = LightProbeUsage.Off };
            Graphics.RenderMesh(draw,_mesh,0,Matrix4x4.identity);
        }

        private void Shoe(Transform foot, Transform person, float fade)
        {
            if (foot == null) return;
            var sole = foot.position + person.forward * .052f;
            var contact = Mathf.InverseLerp(.35f, .23f, sole.y);
            if (contact <= 0f) return;
            sole.y = .157f;
            Patch(sole, person.right * .12f, person.forward * .215f, fade * contact * .62f);
        }

        private void Patch(Vector3 pos, Vector3 x, Vector3 z, float density)
        {
            int i = _points.Count;
            _points.Add(pos-x-z); _coords.Add(new Vector3(-1,-1,density));
            _points.Add(pos+x-z); _coords.Add(new Vector3(1,-1,density));
            _points.Add(pos+x+z); _coords.Add(new Vector3(1,1,density));
            _points.Add(pos-x+z); _coords.Add(new Vector3(-1,1,density));
            _triangles.Add(i); _triangles.Add(i+1); _triangles.Add(i+2);
            _triangles.Add(i); _triangles.Add(i+2); _triangles.Add(i+3);
        }

        public void Dispose()
        {
            if (_mesh != null) Object.Destroy(_mesh);
            if (_surface != null) Object.Destroy(_surface);
        }
    }
}
