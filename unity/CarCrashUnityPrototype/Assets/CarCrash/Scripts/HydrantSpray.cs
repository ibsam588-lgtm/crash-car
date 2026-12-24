using UnityEngine;

namespace CarCrash
{
    // Independent of the detached casting. All timers and particles use scaled time.
    public sealed class HydrantSpray : MonoBehaviour
    {
        private ParticleSystem _water;
        private Transform _pool;
        private Material _wet, _fallback;
        private Vector3 _lean;
        private float _elapsed, _head, _pending;
        public int LiveDroplets => _water != null ? _water.particleCount : 0;

        internal static void Burst(Transform parent, Vector3 position, Vector3 direction, float impactKmh, VehicleImpactEffects effects)
        {
            var root = new GameObject("Broken hydrant water jet");
            root.SetActive(false);
            root.transform.SetParent(parent, false);
            root.transform.position = position;
            var spray = root.AddComponent<HydrantSpray>();
            spray._head = Mathf.Lerp(7.8f, 10.2f, Mathf.InverseLerp(14, 85, impactKmh));
            spray._lean = Vector3.ProjectOnPlane(direction, Vector3.up).normalized * .34f;
            spray.Configure(effects != null ? effects.particleMaterial : null);
            root.SetActive(true);
            spray._water.Play();
            for (int i = 0; i < 22; i++) spray.Emit(1f, true);
        }

        private void Configure(Material material)
        {
            _water = gameObject.AddComponent<ParticleSystem>();
            var main = _water.main;
            main.playOnAwake = false;
            main.maxParticles = 640;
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
            draw.velocityScale = .058f;
            draw.lengthScale = 1.65f;

            var poolShader = Resources.Load<Shader>("HydrantPool");
            if (poolShader == null) return;
            var pool = GameObject.CreatePrimitive(PrimitiveType.Quad);
            pool.name = "Spreading runoff";
            var collider = pool.GetComponent<Collider>();
            collider.enabled = false;
            Destroy(collider);
            _pool = pool.transform;
            _pool.SetParent(transform, false);
            _pool.localPosition = Vector3.up * .012f;
            _pool.localRotation = Quaternion.Euler(90, 0, 0);
            _pool.localScale = new Vector3(.34f, .38f, 1f);
            var surface = pool.GetComponent<Renderer>();
            surface.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            surface.sharedMaterial = _wet = new Material(poolShader);
        }

        private void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0) return;
            _elapsed += dt;
            float pressure = 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(3.6f, 8f, _elapsed));
            _pending = Mathf.Min(26, _pending + dt * 330f * Mathf.Sqrt(pressure));
            while (_pending >= 1f)
            {
                Emit(pressure, false);
                _pending--;
            }
            if (_wet != null)
            {
                float spread = Mathf.Sqrt(Mathf.Clamp01(_elapsed / 4f));
                _pool.localPosition = new Vector3(-.4f * spread, .012f, 0f);
                _pool.localScale = new Vector3(.34f + spread * .81f, .38f + spread * 3f, 1);
                _wet.SetFloat("_Wetness", 1f - Mathf.SmoothStep(0, 1, Mathf.InverseLerp(8f, 13f, _elapsed)));
            }
            if (_elapsed >= 13f) Destroy(gameObject);
        }

        private void Emit(float pressure, bool burst)
        {
            var sample = Random.insideUnitCircle;
            var radial = new Vector3(sample.x, 0, sample.y);
            float choice = Random.value;
            bool foam = choice < .56f && !burst;
            bool splash = choice > .85f && !burst;
            float up = splash ? Random.Range(.7f, 2.2f) :
                _head * (foam ? Random.Range(.9f, 1f) : Random.Range(.47f, 1.08f));
            float width = burst ? 3.6f : splash ? 2.6f : foam ? .26f : 1.4f;
            var velocity = (_lean + radial * width + Vector3.up * up) * pressure;
            float gravity = Mathf.Max(.1f, -Physics.gravity.y);
            const float height = .06f;
            var drop = new ParticleSystem.EmitParams
            {
                position = transform.position + Vector3.up * height + radial * .06f,
                velocity = velocity,
                startLifetime = (velocity.y + Mathf.Sqrt(velocity.y * velocity.y + 2 * gravity * height)) / gravity,
                startSize = foam ? Random.Range(.044f, .105f) : Random.Range(.012f, .043f),
                startColor = Color.Lerp(new Color(.61f, .78f, .85f, .29f), new Color(.97f, 1f, 1f, .79f), Random.value)
            };
            _water.Emit(drop, 1);
        }

        private void OnDestroy()
        {
            if (_wet != null) Destroy(_wet);
            if (_fallback != null) Destroy(_fallback);
        }
    }
}
