using UnityEngine;

namespace CarCrash
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class VehicleImpactEffects : MonoBehaviour
    {
        public Material particleMaterial, ringMaterial;
        public int TotalBursts { get; private set; }
        public float LastImpactRealtime { get; private set; } = -10f;
        public float LastImpactKmh { get; private set; }
        public int LiveParticles => (_sparks != null ? _sparks.particleCount : 0) + (_dust != null ? _dust.particleCount : 0) + (_glass != null ? _glass.particleCount : 0);
        private ParticleSystem _sparks, _dust, _glass, _smoke;
        private ArcadeVehicleController _vehicle;
        private TireTrails _tireTrails;
        internal TireTrails Trails => _tireTrails;
        public bool TireTracksActive => _tireTrails?.Active == true;
        private CrashScoring _scoring;
        private VehicleAudio _audio;
        private float _nextSmoke;
        private readonly Vector3[] _outlets = new Vector3[4];
        private int _outletCount, _nextPulse;
        private float _launchTime = -10f;
        private bool _onThrottle;
#if UNITY_ANDROID && !UNITY_EDITOR
        private float _nextHaptic;
#endif
        private readonly Transform[] _rings = new Transform[3];
        private readonly float[] _ringBorn = { -10f, -10f, -10f };
        private readonly float[] _ringSize = new float[3];
        private readonly Vector3[] _ringPosition = new Vector3[3];
        private MaterialPropertyBlock _block;
        private Vector3 _lastPoint;

        private void Awake()
        {
            _block = new MaterialPropertyBlock();
            _vehicle = GetComponent<ArcadeVehicleController>();
            _scoring = GetComponent<CrashScoring>();
            _sparks = CreateEmitter("Impact sparks", 480, 0.58f, false);
            _dust = CreateEmitter("Impact dust splash", 240, 1.45f, true);
            _glass = CreateEmitter("Impact glass spray", 180, 0.95f, false);
            _smoke = CreateEmitter("Tyre and engine smoke", 110, 1.15f, true);
            if (_vehicle != null) _tireTrails = new TireTrails(_smoke);
            _audio = GetComponent<VehicleAudio>();
            if (_audio == null) _audio = gameObject.AddComponent<VehicleAudio>();
            var sparksRenderer = _sparks.GetComponent<ParticleSystemRenderer>();
            sparksRenderer.renderMode = ParticleSystemRenderMode.Stretch;
            sparksRenderer.lengthScale = 1.5f;
            sparksRenderer.velocityScale = .018f;
            for (var i = 0; i < _rings.Length; i++)
            {
                var ring = GameObject.CreatePrimitive(PrimitiveType.Quad);
                ring.name = "Impact ground splash " + i;
                ring.layer = 2;
                ring.GetComponent<Collider>().enabled = false;
                Destroy(ring.GetComponent<Collider>());
                ring.transform.SetParent(transform, true);
                ring.transform.rotation = Quaternion.Euler(90, 0, 0);
                ring.GetComponent<MeshRenderer>().sharedMaterial = ringMaterial;
                ring.SetActive(false);
                _rings[i] = ring.transform;
            }
        }

        private ParticleSystem CreateEmitter(string name, int limit, float life, bool expanding)
        {
            var obj = new GameObject(name);
            obj.SetActive(false);
            obj.transform.SetParent(transform, false);
            var system = obj.AddComponent<ParticleSystem>();
            var main = system.main;
            main.playOnAwake = false; main.loop = true; main.duration = 3f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = limit; main.startLifetime = life;
            main.gravityModifier = expanding ? -0.06f : 0.7f;
            var emission = system.emission; emission.enabled = false;
            var shape = system.shape; shape.enabled = false;
            var size = system.sizeOverLifetime; size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0, expanding ? 0.45f : 1f, 1, expanding ? 2.8f : 0.25f));
            var color = system.colorOverLifetime; color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                new[] { new GradientAlphaKey(0.85f, 0), new GradientAlphaKey(0.65f, 0.55f), new GradientAlphaKey(0, 1) });
            color.color = gradient;
            system.GetComponent<ParticleSystemRenderer>().sharedMaterial = particleMaterial;
            obj.SetActive(true);
            system.Play();
            return system;
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (collision.contactCount == 0 || collision.collider.GetComponentInParent<CityPedestrian>() != null) return;
            var speed = collision.relativeVelocity.magnitude * 3.6f;
            if (speed < 4f) return;
            var contact = collision.GetContact(0);
            var closingSpeed = Mathf.Abs(Vector3.Dot(contact.normal, collision.relativeVelocity)) * 3.6f;
            var other = collision.rigidbody;
            var surface = ContactSurface(collision, closingSpeed);
            var traffic = other != null && other.TryGetComponent<TrafficImpactTarget>(out _);
            bool policeRam = traffic && other.TryGetComponent<MovingTrafficObstacle>(out var mover) &&
                (mover.PatrolRamming || mover.RecoveringRam);
            if (traffic)
            {
                // A sideswipe has high relative speed but almost no compression. Reserve
                // the full burst for closing speed, consistent with traffic scoring.
                speed = closingSpeed;
                if (closingSpeed < 12f)
                    ScrapeSparks(contact, collision.relativeVelocity);
            }
            if (speed < 12f)
            {
                if (closingSpeed >= 4f) _audio.PlayImpact(surface, speed);
                return;
            }
            if (other == null || (other.mass >= 36f && !traffic))
                _scoring?.RegisterSceneryDamage(contact.point, closingSpeed);
            EmitImpact(traffic ? TrafficDeflection.ContactCenter(collision) : contact.point,
                contact.normal, collision.relativeVelocity, speed, surface, policeRam);
        }

        private void ScrapeSparks(ContactPoint contact, Vector3 relativeVelocity)
        {
            if (Mathf.Abs(contact.normal.y) > .64f) return;
            var slide = Vector3.ProjectOnPlane(relativeVelocity, contact.normal);
            var strength = Mathf.InverseLerp(6f, 28f, slide.magnitude);
            if (strength <= 0f) return;
            // Trail the moving vehicle along the seam instead of spraying across the windshield.
            if (_vehicle != null && Vector3.Dot(slide, transform.forward) * _vehicle.ForwardSpeedKmh > 0f)
                slide = -slide;
            var direction = slide.normalized * 3f + contact.normal * .55f + Vector3.up * .75f;
            Emit(_sparks, contact.point, direction, Mathf.RoundToInt(4f + 5f * strength), .019f, .048f,
                4f + 8f * strength, new Color(1f, .69f, .26f, .95f), .26f);
        }

        private static VehicleImpactSurface ContactSurface(Collision collision, float closingSpeed)
        {
            var material = collision.collider.GetComponentInParent<VehicleImpactMaterial>();
            if (material != null)
            {
                var prop = material.GetComponent<BreakableCityProp>();
                if (prop != null && (prop.Broken || !prop.MeetsBreakThreshold(closingSpeed, collision.impulse.magnitude)))
                    return VehicleImpactSurface.Stone;
                return material.surface;
            }

            var target = collision.collider.GetComponentInParent<ImpactCourseTarget>();
            if (target != null) return target.Surface;
            return collision.rigidbody == null ? VehicleImpactSurface.Stone : VehicleImpactSurface.Metal;
        }

        private void OnCollisionStay(Collision collision)
        {
            if (collision.contactCount == 0 || collision.relativeVelocity.sqrMagnitude < 16f ||
                collision.collider.GetComponentInParent<CityPedestrian>() != null) return;
            var normal = collision.GetContact(0).normal;
            if (Mathf.Abs(normal.y) > .64f) return;
            var speedKmh = Vector3.ProjectOnPlane(collision.relativeVelocity, normal).magnitude * 3.6f;
            if (speedKmh >= 14f) _audio.Scrape(speedKmh);
        }

        public void EmitImpact(Vector3 point, Vector3 normal, Vector3 velocity, float speedKmh,
            VehicleImpactSurface surface = VehicleImpactSurface.Default, bool policeRam = false)
        {
            if (speedKmh < 12f || (Time.unscaledTime - LastImpactRealtime < 0.17f && Vector3.Distance(point, _lastPoint) < 4f)) return;
            TotalBursts++;
            LastImpactRealtime = Time.unscaledTime;
            LastImpactKmh = speedKmh;
            _lastPoint = point;
            var strength = Mathf.InverseLerp(12f, 135f, speedKmh);
            _audio.PlayImpact(surface, speedKmh);
            if (speedKmh >= 52f) ImpactHaptic(strength);
            var origin = point + normal * 0.12f + Vector3.up * 0.12f;
            var direction = normal.normalized + Vector3.up * 0.6f;
            if (surface == VehicleImpactSurface.Metal)
            {
                // Fan hot fragments along the panel seam. The two uneven sprays leave
                // the struck vehicle readable during slow motion.
                var seam = Vector3.Cross(Vector3.up, normal).normalized;
                if (seam.sqrMagnitude < .1f) seam = transform.right;
                // The two bumpers can obscure a low-speed pursuit strike. Start
                // the spray near the corners and carry it along with the car.
                var count = Mathf.RoundToInt(Mathf.Lerp(9, 56, strength)) + (policeRam ? 18 : 0);
                var drift = Vector3.ProjectOnPlane(velocity, normal) * .05f;
                if (policeRam && _vehicle != null) drift += transform.forward * (_vehicle.ForwardSpeedKmh * .16f);
                for (var i = 0; i < count; i++)
                {
                    var side = seam * (Random.value < .5f ? 1f : -1f);
                    var heat = Random.value;
                    var spark = new ParticleSystem.EmitParams
                    {
                        position = point + side * Random.Range(policeRam ? .68f : .08f, .82f) + Vector3.up * Random.Range(-.18f, .12f),
                        velocity = drift + side * (Random.Range(3f, 12f) * (.6f + strength))
                            + normal * Random.Range(-2.4f, 4.8f) + Vector3.up * Random.Range(-1.3f, 3.8f),
                        startSize = Mathf.Lerp(.012f, .031f, heat) * (policeRam ? 1.55f : 1f),
                        startLifetime = Random.Range(.15f, .48f),
                        startColor = Color.Lerp(new Color(1f, .32f, .055f), new Color(1f, .91f, .67f), heat)
                    };
                    _sparks.Emit(spark, 1);
                }
            }
            else if (surface != VehicleImpactSurface.Wood && surface != VehicleImpactSurface.Plastic)
                Emit(_sparks, origin, direction, Mathf.RoundToInt(Mathf.Lerp(16, 78, strength)), .016f, .04f,
                    Mathf.Lerp(6, 16, strength), new Color(1f, .68f, .28f, 1f), .42f);
            Emit(_dust, origin, direction, Mathf.RoundToInt(Mathf.Lerp(12, 42, strength)), .28f, .74f,
                Mathf.Lerp(1.3f, 4.8f, strength), new Color(.52f, .5f, .46f, .26f), 1.1f);
            if (surface == VehicleImpactSurface.Glass || speedKmh > 40f)
                Emit(_glass, origin, direction, Mathf.RoundToInt(Mathf.Lerp(8, 44, strength)), .016f, .066f,
                    Mathf.Lerp(4, 13, strength), new Color(.78f, .87f, .93f, .72f), .76f);
            var slot = TotalBursts % _rings.Length;
            _ringBorn[slot] = Time.time;
            _ringSize[slot] = Mathf.Lerp(2.8f, 7.5f, strength);
            _rings[slot].position = new Vector3(point.x, 0.035f, point.z);
            _ringPosition[slot] = _rings[slot].position;
            _rings[slot].gameObject.SetActive(true);
        }

        private static void Emit(ParticleSystem system, Vector3 position, Vector3 normal, int count, float minSize, float maxSize, float speed, Color color, float life)
        {
            for (var i = 0; i < count; i++)
            {
                var direction = (normal + Random.insideUnitSphere * 1.4f).normalized;
                var emission = new ParticleSystem.EmitParams
                {
                    position = position + Random.insideUnitSphere * 0.18f,
                    velocity = direction * Random.Range(speed * 0.3f, speed),
                    startLifetime = life * Random.Range(0.65f, 1.25f),
                    startSize = Random.Range(minSize, maxSize),
                    startColor = color, rotation = Random.Range(0, 360)
                };
                system.Emit(emission, 1);
            }
        }

        private void FixedUpdate() => _tireTrails?.Sample(_vehicle);
        internal void ResetTireTrails()
        {
            _tireTrails?.Clear();
            _launchTime = -10f;
            _onThrottle = false;
        }

        // Only register real outlets. This keeps the electric coupe and
        // vehicles without exposed tailpipes clear of exhaust effects.
        internal void ClearOutlets() => _outletCount = 0;
        internal void AddOutlet(float x, float y, float z)
        {
            if (_outletCount < _outlets.Length) _outlets[_outletCount++] = new Vector3(x, y, z);
        }

        private void LaunchVapour()
        {
            if (_outletCount == 0 || _vehicle == null || !_vehicle.enabled ||
                !_vehicle.LaunchReady || Time.timeScale <= 0f) return;

            var now = Time.time;
            bool gas = _vehicle.CurrentThrottle > (_onThrottle ? .15f : .55f);
            if (gas && !_onThrottle && now - _launchTime > 1.5f && _vehicle.SpeedKmh < 16f &&
                !_vehicle.StuntFlight && _vehicle.CurrentBrake < .1f)
            {
                _launchTime = now;
                _nextPulse = 0;
            }
            _onThrottle = gas;
            float elapsed = now - _launchTime;
            if (!gas || elapsed > .26f || elapsed < _nextPulse * .055f) return;

            // A short pressure burst expands and falls behind as the car
            // pulls away. World-space particles share the capped smoke pool.
            float pressure = 1f - elapsed / .26f;
            for (int i = 0; i < _outletCount; i++)
            {
                float swirl = Mathf.Sin(i * 4.7f + _nextPulse * 2.3f);
                _smoke.Emit(new ParticleSystem.EmitParams
                {
                    position = transform.TransformPoint(_outlets[i]),
                    velocity = transform.TransformDirection(.21f * swirl, .12f + .1f * swirl, -.85f - 1.8f * pressure),
                    startLifetime = .32f + .12f * pressure,
                    startSize = .105f + .106f * pressure,
                    startColor = new Color(.77f,.81f,.83f,.21f * pressure),
                    rotation = 160f * swirl
                }, 1);
            }
            _nextPulse++;
        }
        private void OnDestroy() => _tireTrails?.Dispose();

        private void LateUpdate()
        {
            _tireTrails?.Draw();
            LaunchVapour();
            if (Time.timeScale > 0f && _vehicle != null && Time.time >= _nextSmoke)
            {
                _nextSmoke = Time.time + .085f;
                if (_scoring != null && _scoring.Damage > 38f)
                {
                    var hood = transform.TransformPoint(new Vector3(0, GetComponent<BoxCollider>().bounds.size.y * .62f, 1.72f));
                    Emit(_smoke, hood, Vector3.up, 2, .21f, .42f, 1.3f, new Color(.30f,.32f,.32f,.29f), 1.4f);
                }
            }
            for (var i = 0; i < _rings.Length; i++)
            {
                if (_rings[i] == null || !_rings[i].gameObject.activeSelf) continue;
                var age = (Time.time - _ringBorn[i]) / 0.55f;
                if (age >= 1f) { _rings[i].gameObject.SetActive(false); continue; }
                _rings[i].position = _ringPosition[i];
                _rings[i].rotation = Quaternion.Euler(90,0,0);
                _rings[i].localScale = Vector3.one * Mathf.Lerp(0.8f, _ringSize[i], age);
                _block.SetColor("_Color", new Color(0.74f, 0.68f, 0.51f, (1f - age) * 0.22f));
                _rings[i].GetComponent<Renderer>().SetPropertyBlock(_block);
            }
        }

        private void ImpactHaptic(float strength)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (Time.unscaledTime < _nextHaptic) return;
            _nextHaptic = Time.unscaledTime + .55f;
            try
            {
                using var unity = new AndroidJavaClass("com.unity3d.player.UnityPlayer");
                using var activity = unity.GetStatic<AndroidJavaObject>("currentActivity");
                using var vibrator = activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
                if (vibrator == null || !vibrator.Call<bool>("hasVibrator")) return;
                using var type = new AndroidJavaClass("android.os.VibrationEffect");
                using var effect = type.CallStatic<AndroidJavaObject>("createOneShot", (long)Mathf.Lerp(19, 35, strength), (int)Mathf.Lerp(54, 98, strength));
                vibrator.Call("vibrate", effect);
            }
            catch (AndroidJavaException) { }
#endif
        }
    }
}
