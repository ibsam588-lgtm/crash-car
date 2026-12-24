using UnityEngine;

namespace CarCrash
{
    // Independent of the detached casting. All timers and particles use scaled time.
    public sealed class HydrantSpray : MonoBehaviour
    {
        private ParticleSystem _water;
        private Material _wet, _jet, _fallback;
        private Mesh _paving, _column;
        private Texture2D _noise;
        private System.Random _random;
        private static readonly int Flow = Shader.PropertyToID("_Flow");
        private Vector3 _lean;
        private readonly RaycastHit[] _overhead = new RaycastHit[12];
        private float _clearance = float.PositiveInfinity;
        private float _elapsed, _head, _pending;
        public int LiveDroplets => _water != null ? _water.particleCount : 0;

        internal static void Burst(Transform parent, Vector3 position, Vector3 direction, float impactKmh, VehicleImpactEffects effects)
        {
            var root = new GameObject("Broken hydrant water jet");
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            var spray = root.AddComponent<HydrantSpray>();
            spray._random = new System.Random(position.GetHashCode());
            spray._head = Mathf.Lerp(7.8f, 10.2f, Mathf.InverseLerp(14, 85, impactKmh));
            spray._lean = Vector3.ProjectOnPlane(direction, Vector3.up).normalized * .34f;
            spray.Configure(effects != null ? effects.particleMaterial : null);
            root.SetActive(true);
            spray._water.Play();
            spray.CheckOverhead();
            for (int i = 0; i < 22; i++) spray.Emit(1f, true);
        }

        private void Configure(Material material)
        {
            _water = gameObject.AddComponent<ParticleSystem>();
            _water.randomSeed = (uint)_random.Next(1, int.MaxValue);
            var main = _water.main;
            main.playOnAwake = false;
            main.maxParticles = 480;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 1f;
            main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
            var emission = _water.emission;
            emission.enabled = false;
            var shape = _water.shape;
            shape.enabled = false;
            var draw = _water.GetComponent<ParticleSystemRenderer>();
            if (material == null)
            {
                var shader = Shader.Find("CarCrash/ImpactParticle");
                if (shader != null) material = _fallback = new Material(shader);
            }
            if (material != null) draw.sharedMaterial = material;
            draw.renderMode = ParticleSystemRenderMode.Stretch;
            draw.velocityScale = .013f;
            draw.lengthScale = 1.1f;

            // A tiny, tileable field sampled at different scales for both surfaces.
            // No changes to Unity's random stream used by traffic and missions.
            var pixels = new byte[64 * 64 * 4];
            _random.NextBytes(pixels);
            _noise = new Texture2D(64, 64, TextureFormat.RGBA32, true, true)
                { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
            // Supply only mip zero. Apply builds the lower levels for the device.
            _noise.SetPixelData(pixels, 0);
            _noise.Apply(true, true);
            _wet = Surface("HydrantPool", _paving = Sheet(false));
            _jet = Surface("HydrantJet", _column = Sheet(true));
            if (_jet != null) _jet.SetVector("_Lean", _lean);
        }

        private Material Surface(string resource, Mesh mesh)
        {
            var shader = Resources.Load<Shader>(resource);
            if (shader == null || !shader.isSupported) return null;
            var obj = new GameObject(resource, typeof(MeshFilter), typeof(MeshRenderer));
            obj.transform.SetParent(transform, false);
            obj.GetComponent<MeshFilter>().sharedMesh = mesh;
            var surface = obj.GetComponent<MeshRenderer>();
            surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var material = new Material(shader) { mainTexture = _noise };
            surface.sharedMaterial = material;
            return material;
        }

        // A ribbon for the pressure column and a folded strip along the western
        // kerb. The two bends align with the bevel on RealisticCityBuilder's slab.
        private static Mesh Sheet(bool jet)
        {
            int rows = jet ? 20 : 4;
            var positions = new Vector3[rows * 2];
            var uv = new Vector2[rows * 2];
            var triangles = new int[(rows - 1) * 6];
            for (int row = 0; row < rows; row++)
            {
                float t = (float)row / (rows - 1);
                float x = row switch { 0 => -1.8f, 1 => .225f, 2 => 1.075f, _ => 2.55f };
                for (int edge = 0; edge < 2; edge++)
                {
                    int i = row * 2 + edge;
                    float side = edge * 2 - 1;
                    positions[i] = jet ? new Vector3(side, 6f*t, 0) :
                        new Vector3(x, row < 2 ? .009f : -.13f, 2.6f * side);
                    uv[i] = jet ? new Vector2(side, t) : new Vector2(x, 2.6f * side);
                }
                if (row == 0) continue;
                int a = row * 2 - 2, k = (row - 1) * 6;
                triangles[k] = a; triangles[k+1] = a+1; triangles[k+2] = a+2;
                triangles[k+3] = a+2; triangles[k+4] = a+1; triangles[k+5] = a+3;
            }
            var mesh = new Mesh { name = jet ? "Pressure column" : "Kerb runoff",
                vertices = positions, uv = uv, triangles = triangles };
            if (jet) mesh.bounds = new Bounds(Vector3.up * 3f, new Vector3(4, 6, 4));
            return mesh;
        }

        // A parked vehicle deflects water out around its wheels. Use one
        // upward probe per active fountain instead of per-particle collisions.
        private void CheckOverhead()
        {
            var count = Physics.RaycastNonAlloc(transform.position + Vector3.up * .02f, Vector3.up,
                _overhead, 5.6f, ~0, QueryTriggerInteraction.Ignore);
            var limit = float.PositiveInfinity;
            for (int i = 0; i < count; i++)
            {
                var body = _overhead[i].rigidbody;
                if (body == null || (!body.TryGetComponent<ArcadeVehicleController>(out _) &&
                    !body.TryGetComponent<MovingTrafficObstacle>(out _))) continue;
                limit = Mathf.Min(limit, Mathf.Max(.08f, _overhead[i].distance));
            }
            // Water takes time to climb back up as the bumper clears the pipe.
            _clearance = Mathf.Min(limit, _clearance + _head * Time.deltaTime);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            _elapsed += dt;
            float pressure = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(3.6f, 8f, _elapsed));
            if (pressure > 0f) CheckOverhead();
            _pending = Mathf.Min(22, _pending + dt * 246f * Mathf.Sqrt(pressure));
            while (_pending >= 1f)
            {
                Emit(pressure, false);
                _pending--;
            }
            if (_jet != null || _wet != null)
            {
                float gravity = Mathf.Max(.1f, -Physics.gravity.y);
                float rise = Mathf.Min(_elapsed, pressure * _head / gravity);
                float height = rise * (pressure * _head - .5f * gravity * rise);
                if (height > _clearance)
                {
                    height = _clearance;
                    float speed = pressure * _head;
                    rise = 2f * height / (speed + Mathf.Sqrt(Mathf.Max(0f, speed * speed - 2f * gravity * height)));
                }
                var flow = new Vector4(_elapsed, pressure, height, rise);
                if (_wet != null) _wet.SetVector(Flow, flow);
                if (_jet != null) _jet.SetVector(Flow, flow);
            }
            if (_elapsed >= 13f) Destroy(gameObject);
        }

        private float Range(float low, float high) => low + (high - low) * (float)_random.NextDouble();

        private void Emit(float pressure, bool burst)
        {
            float angle = Range(0f, 2f * Mathf.PI);
            var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle)) * Mathf.Sqrt(Range(0f,1f));
            float choice = Range(0, 1);
            bool mist = choice < .18f && !burst;
            bool foam = choice < .7f && !burst && !mist;
            bool splash = choice > .85f && !burst;
            float up = mist ? Range(.85f, 2.4f) : splash ? Range(.7f, 2.2f) :
                _head * (foam ? Range(.79f, 1f) : Range(.47f, 1.04f));
            float width = burst ? 3.6f : splash ? 2.6f : foam ? .51f : 1.45f;
            var velocity = (_lean + radial * width + Vector3.up * up) * pressure;
            float gravity = Mathf.Max(.1f, -Physics.gravity.y);
            const float height = .06f;
            if (velocity.y * velocity.y > 2f * gravity * (_clearance - height))
            {
                var capped = Mathf.Sqrt(2f * gravity * (_clearance - height));
                velocity += radial * ((velocity.y - capped) * .56f);
                velocity.y = capped;
            }
            var drop = new ParticleSystem.EmitParams
            {
                position = transform.position + Vector3.up * height + radial * .06f,
                velocity = velocity,
                startLifetime = (velocity.y + Mathf.Sqrt(velocity.y * velocity.y + 2 * gravity * height)) / gravity,
                startSize = mist ? Range(.28f,.68f) : foam && _jet == null ? Range(.07f,.14f) : Range(.009f,.032f),
                startColor = mist ? new Color(.8f,.92f,1f,.095f) :
                    Color.Lerp(new Color(.61f, .78f, .85f, .29f), new Color(.97f, 1f, 1f, .79f), Range(0,1))
            };
            _water.Emit(drop, 1);
        }

        private void OnDestroy()
        {
            if (_wet != null) Destroy(_wet);
            if (_jet != null) Destroy(_jet);
            if (_noise != null) Destroy(_noise);
            if (_column != null) Destroy(_column);
            if (_paving != null) Destroy(_paving);
            if (_fallback != null) Destroy(_fallback);
        }
    }
}
