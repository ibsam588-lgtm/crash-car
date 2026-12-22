using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // World-space streaks and wheel mist use the existing mobile soft-particle material.
    // Wetness lags the shower so roads still glisten during a break in the rain.
    internal sealed class CoastalRain
    {
        private static readonly int Weather = Shader.PropertyToID("_ElysianRain");
        private static readonly int RearLights = Shader.PropertyToID("_ElysianRearLights");
        private readonly ArcadeVehicleController _car;
        private readonly ParticleSystem _drops, _mist;
        private float _elapsed, _intensity, _wetness, _mistBudget;
        private bool _fogApplied;
        private float _density;
        private Color _fog;

        internal CoastalRain(ArcadeVehicleController car)
        {
            _car = car;
            var effects = car.GetComponent<VehicleImpactEffects>();
            var material = effects != null ? effects.particleMaterial : null;
            _drops = Emitter("Wind-driven rain", material, 900, true);
            _mist = Emitter("Wet tyre spray", material, 90, false);
            Shader.SetGlobalVector(Weather, Vector4.zero);
        }

        private static ParticleSystem Emitter(string name, Material material, int capacity, bool rain)
        {
            var obj = new GameObject(name);
            obj.SetActive(false);
            var system = obj.AddComponent<ParticleSystem>();
            var main = system.main;
            main.maxParticles = capacity;
            main.playOnAwake = false;
            main.loop = true;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.startColor = new Color(.76f, .9f, 1, .45f);
            main.startSize = new ParticleSystem.MinMaxCurve(.022f, .043f);
            main.startSpeed = 22;
            main.startLifetime = .66f;
            var emission = system.emission;
            emission.enabled = rain;
            var shape = system.shape;
            shape.enabled = rain;
            shape.shapeType = ParticleSystemShapeType.Box;
            shape.scale = new Vector3(27, 33, 1);
            var renderer = system.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            if (rain)
            {
                renderer.renderMode = ParticleSystemRenderMode.Stretch;
                renderer.velocityScale = .021f;
                renderer.lengthScale = 1;
                renderer.maxParticleSize = .05f;
            }
            else
            {
                var size = system.sizeOverLifetime;
                size.enabled = true;
                size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.Linear(0, .3f, 1, 1.6f));
                var fade = system.colorOverLifetime;
                fade.enabled = true;
                var gradient = new Gradient();
                gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
                    new[] { new GradientAlphaKey(1, 0), new GradientAlphaKey(0, 1) });
                fade.color = gradient;
            }
            return system;
        }

        internal void Tick(Transform camera, Rigidbody body, GarageVehicle spec, bool enabled, CarCrashHudInput.RunPhase phase)
        {
            if (phase == CarCrashHudInput.RunPhase.Showroom)
            {
                _intensity = _wetness = 0;
                enabled = false;
            }
            var preview = phase is CarCrashHudInput.RunPhase.Home or CarCrashHudInput.RunPhase.Briefing or CarCrashHudInput.RunPhase.Countdown;
            var dt = preview ? Time.unscaledDeltaTime : Time.deltaTime;
            if (enabled) _elapsed += dt;
            else _elapsed = 0;
            var wave = .56f + .35f * Mathf.Sin(_elapsed * .132f) + .21f * Mathf.Cos(_elapsed * .31f);
            var target = enabled ? Mathf.Clamp01(wave) : 0;
            _intensity = Mathf.MoveTowards(_intensity, target, dt * .55f);
            _wetness = Mathf.MoveTowards(_wetness, Mathf.Clamp01(_intensity * 2.5f), dt * (!enabled ? .6f : _intensity > .25f ? .31f : .045f));
            var forward = _car.transform.forward;
            Shader.SetGlobalVector(Weather, new Vector4(_wetness, _intensity, forward.x, forward.z));
            if (_wetness <= 0 && _intensity <= 0)
            {
                if (_drops.gameObject.activeSelf)
                {
                    _drops.gameObject.SetActive(false);
                    _mist.gameObject.SetActive(false);
                }
                return;
            }

            var size = spec != null ? spec.size : new Vector3(1.9f, 1.45f, 4.6f);
            var rear = _car.transform.position - forward * (size.z * .48f);
            Shader.SetGlobalVector(RearLights, new Vector4(rear.x, rear.z, size.x * .37f,
                body.position.y < .4f ? .15f + .85f * _car.CurrentBrake : 0));
            if (!_drops.gameObject.activeSelf)
            {
                _drops.gameObject.SetActive(true);
                _mist.gameObject.SetActive(true);
                _drops.Play();
                _mist.Play();
            }
            var main = _drops.main;
            if (main.useUnscaledTime != preview) main.useUnscaledTime = preview;
            var wind = new Vector3(.09f + .07f * Mathf.Sin(_elapsed * .5f), -1, .05f);
            var ahead = Vector3.ProjectOnPlane(camera.forward, Vector3.up).normalized;
            if (ahead.sqrMagnitude < .1f) ahead = Vector3.forward;
            var centre = camera.position + ahead * 8 + body.linearVelocity * .45f - wind * 13;
            centre.y = Mathf.Max(14, camera.position.y + 7);
            _drops.transform.SetPositionAndRotation(centre, Quaternion.LookRotation(wind, ahead));
            var emission = _drops.emission;
            emission.rateOverTime = _intensity * 1280;
            _mist.transform.position = body.position;
            if (phase != CarCrashHudInput.RunPhase.Driving || _car.SpeedKmh < 14) return;
            _mistBudget += Mathf.Min(75, _car.SpeedKmh) * _wetness * dt;
            while (_mistBudget >= 1)
            {
                _mistBudget--;
                Spray(_car.rearLeftCollider, -1);
                Spray(_car.rearRightCollider, 1);
            }
        }

        private void Spray(WheelCollider wheel, float side)
        {
            if (!wheel.GetGroundHit(out var hit) || hit.point.y > .22f) return;
            var spray = new ParticleSystem.EmitParams
            {
                position = hit.point + Vector3.up * .16f,
                velocity = _car.transform.right * (side * .85f) + Vector3.up * 1.25f - _car.transform.forward * 1.6f,
                startLifetime = .36f,
                startColor = new Color(.8f, .88f, .93f, .25f),
                startSize = .65f
            };
            _mist.Emit(spray, 1);
        }

        // Scope the mist to the driving camera so day/night changes and the garage are unaffected.
        internal void BeforeRender()
        {
            if (_intensity <= 0 || _fogApplied) return;
            _fogApplied = true;
            _density = RenderSettings.fogDensity;
            _fog = RenderSettings.fogColor;
            RenderSettings.fogDensity = _density + .0045f * _intensity;
            RenderSettings.fogColor = Color.Lerp(_fog, new Color(.68f, .78f, .91f) * _fog.grayscale, .7f * _intensity);
        }

        internal void AfterRender()
        {
            if (!_fogApplied) return;
            RenderSettings.fogDensity = _density;
            RenderSettings.fogColor = _fog;
            _fogApplied = false;
        }

        internal void Dispose()
        {
            AfterRender();
            Shader.SetGlobalVector(Weather, Vector4.zero);
            if (_drops != null) Object.Destroy(_drops.gameObject);
            if (_mist != null) Object.Destroy(_mist.gameObject);
        }
    }
}
