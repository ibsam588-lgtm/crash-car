using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    [DefaultExecutionOrder(-1000)]
    public sealed class CityLightingRig : MonoBehaviour
    {
        // Keep the original day/night save values when upgrading an existing installation.
        public enum TimeOfDay { Day = 0, Night = 1, Sunset = 2 }
        public const string NightPreferenceKey = "CarCrash.NightMode";
        public static TimeOfDay CurrentTime => (TimeOfDay)PlayerPrefs.GetInt(NightPreferenceKey, 0);
        public static bool NightEnabled => CurrentTime == TimeOfDay.Night;
        private static readonly Quaternion SunsetRotation = Quaternion.Euler(9.5f, -176f, 0f);
        private const int StreetLightCount = 3;
        private const float StreetLightReach = 54f;

        private static CityLightingRig _active;
        private readonly List<(Light light, Color color, float intensity, Quaternion rotation)> _dayLights = new();
        private Material _daySky, _coastalSky, _nightSky, _sunsetSky;
        private Texture2D _cloudNoise;
        private Color _dayFog;
        private float _dayDensity, _dayReflection;
        private SphericalHarmonicsL2 _dayAmbient, _nightAmbient, _sunsetAmbient;
        private ArcadeVehicleController _vehicle;
        private VehicleGarage _garage;
        private readonly Light[] _headlights = new Light[2];
        private readonly Light[] _streetLights = new Light[StreetLightCount];
        private readonly BreakableCityProp[] _nearbyLamps = new BreakableCityProp[StreetLightCount];
        private readonly float[] _lampDistances = new float[StreetLightCount];
        private readonly List<BreakableCityProp> _streetFixtures = new();
        private float _nextStreetLightUpdate;
        private CityLampBloom _lampBloom;
        private bool _lampsOn;

        public static void SetNightEnabled(bool enabled) => SetTimeOfDay(enabled ? TimeOfDay.Night : TimeOfDay.Day);

        public static void SetTimeOfDay(TimeOfDay time)
        {
            if (CurrentTime == time) return;
            PlayerPrefs.SetInt(NightPreferenceKey, (int)time);
            PlayerPrefs.Save();
            if (_active != null) _active.Apply(time);
        }

        private void OnEnable()
        {
            // Procedural scenes have no baked lighting asset. Supply a real ambient probe
            // explicitly so the shaded street and metallic bodywork also light in WebGL.
            _active = this;
            _daySky = RenderSettings.skybox;
            var daylight = Resources.Load<Shader>("ElysianDaySky");
            if (daylight != null && daylight.isSupported && _daySky != null && _daySky.HasProperty("_MainTex"))
            {
                if (_coastalSky == null) _coastalSky = new Material(daylight) { name = "Elysian daylight" };
                _coastalSky.SetTexture("_MainTex", _daySky.GetTexture("_MainTex"));
                _coastalSky.SetTexture("_CloudNoise", CoastalClouds());
                _coastalSky.SetVector("_SunDirection", RenderSettings.sun != null ?
                    -RenderSettings.sun.transform.forward : Vector3.up);
            }
            Shader.SetGlobalTexture("_ElysianWaveNoise", CoastalClouds());
            _dayFog = RenderSettings.fogColor;
            _dayDensity = RenderSettings.fogDensity;
            _dayReflection = RenderSettings.reflectionIntensity;
            _dayLights.Clear();
            foreach (var light in FindObjectsByType<Light>(FindObjectsSortMode.None))
                if (light.type == LightType.Directional)
                    _dayLights.Add((light, light.color, light.intensity, light.transform.rotation));

            _dayAmbient = new SphericalHarmonicsL2();
            _dayAmbient.AddAmbientLight(new Color(.29f, .33f, .40f));
            _dayAmbient.AddDirectionalLight(Vector3.up, new Color(.51f, .60f, .73f), .32f);
            _sunsetAmbient = new SphericalHarmonicsL2();
            _sunsetAmbient.AddAmbientLight(new Color(.285f, .264f, .33f));
            _sunsetAmbient.AddDirectionalLight(Vector3.up, new Color(.54f, .62f, .94f), .36f);
            _nightAmbient = new SphericalHarmonicsL2();
            _nightAmbient.AddAmbientLight(new Color(.235f, .255f, .32f));
            _nightAmbient.AddDirectionalLight(Vector3.up, new Color(.55f, .63f, .82f), .38f);
            var shader = Resources.Load<Shader>("ElysianNightSky");
            if (_nightSky == null && shader != null && shader.isSupported)
                _nightSky = new Material(shader) { name = "Elysian night sky" };
            else if (_nightSky == null && _daySky != null && _daySky.HasProperty("_Exposure"))
            {
                _nightSky = new Material(_daySky) { name = "Elysian night sky fallback" };
                _nightSky.SetFloat("_Exposure", _daySky.GetFloat("_Exposure") * .24f);
            }
            Apply(CurrentTime);
        }

        private Texture2D CoastalClouds()
        {
            if (_cloudNoise != null) return _cloudNoise;
            // One small, repeatable mip chain for the cloud layers. Keep gameplay RNG independent.
            const int side = 64;
            var noise = new System.Random(8821);
            var pixels = new Color32[side * side];
            for (var i = 0; i < pixels.Length; i++)
                pixels[i] = new Color32((byte)noise.Next(256), (byte)noise.Next(256), (byte)noise.Next(256), 255);
            _cloudNoise = new Texture2D(side, side, TextureFormat.RGBA32, true, true)
            {
                name = "Coastal cloud layers", wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Trilinear
            };
            _cloudNoise.SetPixels32(pixels);
            _cloudNoise.Apply(true, true);
            return _cloudNoise;
        }

        private Material SunsetSky()
        {
            if (_sunsetSky != null) return _sunsetSky;
            var shader = Resources.Load<Shader>("ElysianSunsetSky");
            if (shader == null || !shader.isSupported) return _daySky;

            _sunsetSky = new Material(shader) { name = "Elysian sunset sky" };
            _sunsetSky.SetTexture("_CloudNoise", CoastalClouds());
            _sunsetSky.SetVector("_SunDirection", SunsetRotation * Vector3.back);
            return _sunsetSky;
        }

        private void Start()
        {
            _vehicle = FindFirstObjectByType<CarCrashHudInput>()?.vehicle;
            var signals = GetComponent<CityTrafficSignals>() ?? gameObject.AddComponent<CityTrafficSignals>();
            signals.Initialize(_vehicle != null ? _vehicle.transform : null);
            if (_vehicle == null) return;
            _garage = _vehicle.GetComponent<VehicleGarage>();
            _headlights[0] = CreateSpot("Night driving headlights", _vehicle.transform, LightRenderMode.ForcePixel);
            _headlights[1] = CreateSpot("Passenger-side night headlight", _vehicle.transform, LightRenderMode.ForcePixel);
            foreach (var prop in GetComponentsInChildren<BreakableCityProp>())
                if (prop.name.StartsWith("Breakaway streetlight", System.StringComparison.Ordinal)) _streetFixtures.Add(prop);
            for (var index = 0; index < _streetLights.Length; index++)
            {
                var light = CreateSpot($"Night road lighting {index + 1}", transform, LightRenderMode.Auto);
                light.color = new Color(1f, .83f, .67f);
                light.range = 18f;
                light.spotAngle = 108f;
                light.innerSpotAngle = 51f;
                light.intensity = 2.3f;
                _streetLights[index] = light;
            }
            SetNightLights(NightEnabled);
        }

        private static Light CreateSpot(string name, Transform parent, LightRenderMode mode)
        {
            var light = new GameObject(name).AddComponent<Light>();
            light.transform.SetParent(parent, false);
            light.type = LightType.Spot;
            light.shadows = LightShadows.None;
            light.renderMode = mode;
            light.enabled = false;
            return light;
        }

        private void LateUpdate()
        {
            if (_lampsOn && _vehicle != null)
            {
                _lampBloom ??= new CityLampBloom();
                _lampBloom.Draw(_vehicle.transform.position, _streetFixtures);
            }
            if (_headlights[0] == null || !_headlights[0].enabled) return;
            PositionHeadlights();
            if (Time.unscaledTime < _nextStreetLightUpdate) return;
            _nextStreetLightUpdate = Time.unscaledTime + .22f;
            UpdateStreetLights();
        }

        private void PositionHeadlights()
        {
            var car = _garage != null ? _garage.Current : null;
            var height = car != null ? car.size.y : 1.3f;
            var left = new Vector3(car != null ? -car.size.x * .34f : -.68f,
                Mathf.Clamp(height * .53f, .52f, 1.23f), car != null ? car.size.z * .49f : 2.28f);
            var right = new Vector3(-left.x, left.y, left.z);
            if (_garage != null && _garage.TryGetHeadlightLenses(out var fittedLeft, out var fittedRight))
            {
                left = fittedLeft;
                right = fittedRight;
            }
            AimHeadlight(_headlights[0], left);
            AimHeadlight(_headlights[1], right);
        }

        private void AimHeadlight(Light beam, Vector3 lens)
        {
            var angle = _garage != null ? _garage.HeadlightAngle : 56f;
            beam.transform.localPosition = lens + Vector3.forward * .09f;
            beam.transform.localRotation = Quaternion.Euler(Mathf.Clamp(lens.y * 4.6f, 2.8f, 6.1f), 0f, 0f);
            beam.color = _garage != null ? _garage.HeadlightColor : new Color(.87f, .94f, 1f);
            beam.range = _garage != null ? _garage.HeadlightRange : 48f;
            beam.spotAngle = angle;
            beam.innerSpotAngle = angle * .55f;
            beam.intensity = (_garage != null ? _garage.HeadlightIntensityScale : 1f) * 1.92f;
        }

        private void UpdateStreetLights()
        {
            var position = _vehicle.transform.position;
            var heading = _vehicle.transform.forward;
            for (var index = 0; index < _nearbyLamps.Length; index++)
            {
                _nearbyLamps[index] = null;
                _lampDistances[index] = float.PositiveInfinity;
            }
            foreach (var fixture in _streetFixtures)
            {
                if (fixture == null || fixture.Broken || !fixture.gameObject.activeInHierarchy) continue;
                var delta = fixture.transform.position - position;
                var distance = delta.sqrMagnitude;
                if (distance > StreetLightReach * StreetLightReach) continue;
                var priority = distance + Mathf.Max(0f, -Vector3.Dot(heading, delta)) * 9f;
                for (var index = 0; index < _nearbyLamps.Length; index++)
                {
                    if (priority >= _lampDistances[index]) continue;
                    for (var shift = _nearbyLamps.Length - 1; shift > index; shift--)
                    {
                        _nearbyLamps[shift] = _nearbyLamps[shift - 1];
                        _lampDistances[shift] = _lampDistances[shift - 1];
                    }
                    _nearbyLamps[index] = fixture;
                    _lampDistances[index] = priority;
                    break;
                }
            }
            for (var index = 0; index < _streetLights.Length; index++)
            {
                var light = _streetLights[index];
                var lamp = _nearbyLamps[index];
                if (light == null) continue;
                light.enabled = lamp != null;
                if (lamp == null) continue;
                var foot = lamp.transform.position;
                var avenue = CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, foot.x);
                var inward = Mathf.Sign(avenue - foot.x);
                light.transform.SetPositionAndRotation(foot + new Vector3(inward * 2.15f, 6.23f, 0f),
                    Quaternion.LookRotation(new Vector3(inward * .35f, -1f, 0f), Vector3.forward));
            }
        }

        private void Apply(TimeOfDay time)
        {
            var night = time == TimeOfDay.Night;
            var sunset = time == TimeOfDay.Sunset;
            _lampsOn = sunset || night;
            RenderSettings.ambientMode = AmbientMode.Custom;
            RenderSettings.ambientProbe = sunset ? _sunsetAmbient : night ? _nightAmbient : _dayAmbient;
            RenderSettings.skybox = sunset ? SunsetSky() : night && _nightSky != null ?
                _nightSky : (_coastalSky != null ? _coastalSky : _daySky);
            RenderSettings.fogColor = sunset ? new Color(.79f, .56f, .49f) : night ? new Color(.094f, .166f, .265f) : Color.Lerp(_dayFog, new Color(.36f, .56f, .76f), .64f);
            RenderSettings.fogDensity = sunset ? .0037f : night ? .0037f : _dayDensity * .91f;
            RenderSettings.reflectionIntensity = _dayReflection * (sunset ? .84f : night ? .57f : 1f);
            Shader.SetGlobalFloat("_ElysianWindowLights", sunset ? .55f : night ? 1f : 0f);
            Shader.SetGlobalColor("_ElysianShopGlow", night ? new Color(1f,.46f,.16f) : new Color(.95f,.39f,.14f));
            foreach (var state in _dayLights)
            {
                if (state.light == null) continue;
                var sun = state.light == RenderSettings.sun;
                state.light.transform.rotation = sunset && sun ? SunsetRotation : state.rotation;
                state.light.color = sunset ? (sun ? new Color(1f, .76f, .52f) : new Color(.59f, .74f, 1f))
                    : night ? new Color(.73f, .81f, 1f) : state.color;
                state.light.intensity = state.intensity * (sunset ? (sun ? 1.16f : 1.6f) : night ? .44f : 1f);
            }
            SetNightLights(night);
        }

        private void SetNightLights(bool night)
        {
            foreach (var beam in _headlights) if (beam != null) beam.enabled = night;
            if (_headlights[0] == null) return;
            if (night)
            {
                PositionHeadlights();
                UpdateStreetLights();
            }
            else foreach (var light in _streetLights) if (light != null) light.enabled = false;
        }

        private void OnDisable()
        {
            if (_active == this)
            {
                Apply(TimeOfDay.Day);
                RenderSettings.skybox = _daySky;
                Shader.SetGlobalTexture("_ElysianWaveNoise", null);
                _active = null;
            }
        }

        private void OnDestroy()
        {
            _lampBloom?.Dispose();
            if (_coastalSky != null) Destroy(_coastalSky);
            if (_nightSky != null) Destroy(_nightSky);
            if (_sunsetSky != null) Destroy(_sunsetSky);
            if (_cloudNoise != null) Destroy(_cloudNoise);
            foreach (var beam in _headlights) if (beam != null) Destroy(beam.gameObject);
        }
    }
}
