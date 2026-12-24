using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // All four tires share one world-space mesh. Only new marks upload geometry.
    // Older segments fade in the shader on the same clock as the simulation.
    internal sealed class TireTrails
    {
        private const int Capacity = 512;
        private const float Lifetime = 7f;
        internal struct Contact
        {
            public bool active;
            public Vector3 point, edge;
            public float distance, strength, nextPuff;
        }

        private readonly Contact[] _tires = new Contact[4];
        private readonly Vector3[] _positions = new Vector3[Capacity * 4];
        private readonly Vector4[] _tread = new Vector4[Capacity * 4];
        private readonly Mesh _mesh;
        private readonly Material _rubber;
        private readonly ParticleSystem _smoke;
        private int _cursor;
        private bool _dirty;
        private float _expires;
        public bool Active => Time.time < _expires;

        public TireTrails(ParticleSystem smoke)
        {
            _smoke = smoke;
            var shader = Resources.Load<Shader>("TireRubber");
            if (shader == null || !shader.isSupported) return;
            _rubber = new Material(shader) { name = "Deposited tire rubber" };
            _rubber.SetFloat("_Lifetime", Lifetime);
            _mesh = new Mesh { name = "Road tire trails" };
            _mesh.MarkDynamic();
            _mesh.vertices = _positions;
            var triangles = new int[Capacity * 6];
            for (int i = 0, v = 0; i < triangles.Length; i += 6, v += 4)
            {
                triangles[i] = v;
                triangles[i + 1] = triangles[i + 3] = v + 2;
                triangles[i + 2] = triangles[i + 4] = v + 1;
                triangles[i + 5] = v + 3;
            }
            _mesh.triangles = triangles;
        }

        public void Sample(ArcadeVehicleController car)
        {
            float speed = Mathf.InverseLerp(17f, 44f, car.SpeedKmh);
            if (speed <= 0f || !car.enabled || !car.LaunchReady)
            {
                System.Array.Clear(_tires, 0, _tires.Length);
                return;
            }
            SampleWheel(0, car.frontLeftCollider, speed);
            SampleWheel(1, car.frontRightCollider, speed);
            SampleWheel(2, car.rearLeftCollider, speed);
            SampleWheel(3, car.rearRightCollider, speed);
        }

        private void SampleWheel(int index, WheelCollider wheel, float speed)
        {
            ref var tire = ref _tires[index];
            // The city uses mesh colliders for the pavement. Never draw across
            // an airborne gap, a wall, or the roof of another vehicle.
            if (wheel == null || !wheel.enabled || !wheel.GetGroundHit(out var hit) ||
                hit.normal.y < .97f || hit.collider is not MeshCollider || hit.collider.attachedRigidbody != null)
            {
                tire = default;
                return;
            }
            var slide = Mathf.InverseLerp(.28f, .86f, Mathf.Abs(hit.sidewaysSlip));
            var lockup = wheel.brakeTorque > 0f ? Mathf.InverseLerp(.08f, .65f, Mathf.Abs(hit.forwardSlip)) : 0f;
            var stress = Mathf.Max(slide, lockup) * speed;
            Deposit(ref tire, index, hit.point, hit.normal, hit.sidewaysDir, hit.forwardDir, wheel.radius, stress);
        }

        // A released civilian vehicle has no WheelColliders. Reuse the existing
        // world-space mesh and particle pool instead of allocating one per car.
        public void SampleSkid(ref Contact tire, Transform wheel, float radius, Rigidbody body)
        {
            if (_mesh == null || wheel == null) return;
            var axis = body.rotation * Vector3.right;
            float slip = Mathf.Abs(Vector3.Dot(body.GetPointVelocity(wheel.position), axis));
            float stress = Mathf.InverseLerp(1.8f, 9f, slip);
            if (stress <= 0 || !Physics.Raycast(wheel.position, Vector3.down, out var hit, radius + .16f,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore) ||
                hit.normal.y < .97f || hit.collider is not MeshCollider || hit.rigidbody != null)
            {
                tire = default;
                return;
            }
            Deposit(ref tire, 2, hit.point, hit.normal, axis, body.rotation * Vector3.forward, radius, stress);
        }

        private void Deposit(ref Contact tire, int index, Vector3 ground, Vector3 normal, Vector3 sideways,
            Vector3 forward, float radius, float stress)
        {
            if (stress < .06f && !tire.active) return;

            if (index >= 2 && stress > .22f && Time.time >= tire.nextPuff)
            {
                tire.nextPuff = Time.time + .08f;
                Puff(ground, normal, sideways, forward, stress);
            }

            // Clear the lane paint while keeping navigation arrows above the rubber.
            var point = ground + Vector3.up * .029f;
            var delta = point - tire.point;
            if (!tire.active || delta.sqrMagnitude > 9f)
            {
                tire.active = true;
                tire.point = point;
                tire.edge = Vector3.zero;
                tire.distance = tire.strength = 0f;
                return;
            }
            if (delta.sqrMagnitude < .36f)
            {
                if (stress < .06f) tire = default;
                return;
            }
            var edge = Vector3.Cross(normal, delta).normalized * Mathf.Clamp(radius * .37f, .095f, .31f);
            if (tire.edge == Vector3.zero) tire.edge = edge;
            if (Vector3.Dot(tire.edge, edge) < 0f) edge = -edge;
            var length = tire.distance + delta.magnitude;
            var opacity = stress * (index < 2 ? .40f : .65f);
            var start = _cursor * 4;
            Edge(start, tire.point, tire.edge, tire.distance, tire.strength);
            Edge(start + 2, point, edge, length, opacity);
            _cursor = (_cursor + 1) % Capacity;
            _expires = Time.time + Lifetime;
            _dirty = true;
            tire.active = stress >= .06f;
            tire.point = point;
            tire.edge = edge;
            tire.distance = length;
            tire.strength = opacity;
        }

        private void Puff(Vector3 ground, Vector3 normal, Vector3 sideways, Vector3 forward, float stress)
        {
            // Two low, rolling wisps share the existing capped engine-smoke pool.
            var curl = Mathf.Sin(Time.time * 23f + ground.x);
            for (var i = 0; i < 2; i++)
            {
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = ground + normal * (.09f + i * .04f),
                    velocity = normal * (.3f + i * .34f) + sideways * (curl * .55f - i * .15f)
                        - forward * (.38f + i * .34f),
                    startLifetime = .68f + .34f * stress,
                    startSize = .21f + .26f * stress + curl * .06f,
                    startColor = new Color(.76f, .78f, .78f, .32f * stress)
                }, 1);
            }
        }

        private void Edge(int i, Vector3 center, Vector3 side, float distance, float opacity)
        {
            _positions[i] = center - side;
            _positions[i + 1] = center + side;
            _tread[i] = new Vector4(-1f, distance, Time.time, opacity);
            _tread[i + 1] = new Vector4(1f, distance, Time.time, opacity);
        }

        public void Draw()
        {
            if (!Active || _mesh == null) return;
            if (_dirty)
            {
                _mesh.SetVertices(_positions);
                _mesh.SetUVs(0, _tread);
                _dirty = false;
            }
            var draw = new RenderParams(_rubber)
            {
                worldBounds = _mesh.bounds, receiveShadows = false, shadowCastingMode = ShadowCastingMode.Off
            };
            Graphics.RenderMesh(draw, _mesh, 0, Matrix4x4.identity);
        }

        public void Clear()
        {
            System.Array.Clear(_tires, 0, _tires.Length);
            System.Array.Clear(_positions, 0, _positions.Length);
            _cursor = 0;
            _expires = 0f;
            _smoke.Clear(false);
        }

        public void Dispose()
        {
            if (_rubber != null) Object.Destroy(_rubber);
            if (_mesh != null) Object.Destroy(_mesh);
        }
    }
}
