using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class CrashScoring : MonoBehaviour
    {
        public int scorePerKmh = 42;
        public float slowMotionScale = 0.24f;
        public float slowMotionSeconds = 0.62f;
        public float minimumImpactKmh = 28f;
        public float impactCooldownSeconds = 0.14f;

        public int Score { get; private set; }
        public int Hits { get; private set; }
        public float Damage { get; private set; }
        public int DamageRevision { get; private set; }
        public int PatrolRams { get; private set; }
        public float PowerLoss => Mathf.SmoothStep(0f, .58f, Mathf.InverseLerp(65f, 100f, Damage));
        public bool PowerLimited => Damage > 65f;
        internal void RepairForRecovery()
        {
            if (!PowerLimited) return;
            // Roadside repair restores power, leaving some wear until the next run.
            Damage = 30f;
            LastDamageKmh = 0f;
            DamageRevision++;
        }
        public float LastDamageKmh { get; private set; }
        public Vector3 LastDamagePoint { get; private set; }
        public int LastImpactScore { get; private set; }
        public string LastImpactLabel { get; private set; }
        public float LastImpactKmh { get; private set; }
        public int LastChainDepth { get; private set; }
        public int PeakChainDepth { get; private set; }
        public float LastMultiplier { get; private set; } = 1f;
        public float LastImpactRealtime { get; private set; } = -10f;
        public bool SlowMotionActive => _slowMotionRoutine != null;
        public bool SimulationPaused { get; private set; }
        public bool AwardCityPropPoints { get; set; } = true;
        internal bool WaitingForDriver { get; set; }
        public SmashStreak Streak { get; } = new();
        public bool ImpactSlowMotionEnabled { get; set; } = true;

        private Coroutine _slowMotionRoutine;
        private float _activeSlowMotionScale = 1f;

        // Pause owns the clock even when an impact coroutine is running.
        public void SetSimulationPaused(bool paused)
        {
            SimulationPaused = paused;
            ApplyTimeScale();
        }

        private void ApplyTimeScale()
        {
            Time.timeScale = SimulationPaused ? 0f : (_slowMotionRoutine != null ? _activeSlowMotionScale : 1f);
            Time.fixedDeltaTime = 0.02f * (Time.timeScale > 0f ? Time.timeScale : 1f);
        }

        private void OnDisable()
        {
            StopAllCoroutines();
            _slowMotionRoutine = null;
            Time.timeScale = 1f;
            Time.fixedDeltaTime = 0.02f;
        }
        public void RegisterTrafficImpact(
            TrafficImpactTarget target,
            Vector3 point,
            Vector3 relativeVelocity,
            float impactKmh,
            int chainDepth)
        {
            if (WaitingForDriver || target == null || impactKmh < minimumImpactKmh)
            {
                return;
            }

            Hits += 1;
            LastChainDepth = Mathf.Clamp(chainDepth, 0, 8);
            PeakChainDepth = Mathf.Max(PeakChainDepth, LastChainDepth);
            LastMultiplier = 1f + Mathf.Min(LastChainDepth, 6) * 0.48f + Mathf.Min(Hits - 1, 8) * 0.10f;
            // A remote chain earns points but only a direct hit dents the player's car.
            if (LastChainDepth == 0) RegisterDamage(point, impactKmh, impactKmh * .08f);
            LastImpactKmh = impactKmh;
            LastImpactScore = Mathf.RoundToInt(impactKmh * scorePerKmh * LastMultiplier + LastChainDepth * 520f);
            LastImpactLabel = LastChainDepth > 0 ? $"Chain reaction  x{LastChainDepth + 1}" :
                target.IsPatrol ? "Patrol disabled" : "Traffic impact";
            BankHit(LastImpactScore);
            GetComponent<VehicleImpactEffects>()?.EmitImpact(point, -relativeVelocity.normalized, relativeVelocity,
                impactKmh, VehicleImpactSurface.Metal);

            if (LastChainDepth == 0)
            {
                var direction = relativeVelocity.sqrMagnitude > 0.01f ? relativeVelocity.normalized : transform.forward;
                KickLooseParts(point, direction, impactKmh);
            }

            if (ImpactSlowMotionEnabled)
            {
                if (_slowMotionRoutine != null) StopCoroutine(_slowMotionRoutine);
                _slowMotionRoutine = StartCoroutine(SlowMotionBurst(LastChainDepth));
            }

            Debug.Log($"[CrashChain] vehicle={target.name} depth={LastChainDepth} impact={impactKmh:F1} score={LastImpactScore} total={Score}");
        }

        public void RegisterCityPropBreak(VehicleImpactSurface surface, float speedKmh)
        {
            if (WaitingForDriver || !AwardCityPropPoints || SimulationPaused) return;
            var (label, points) = surface switch
            {
                VehicleImpactSurface.Glass => ("Storefront glass", 80),
                VehicleImpactSurface.Wood => ("Tree down", 125),
                VehicleImpactSurface.Metal => ("Street fixture", 65),
                _ => ("Street prop", 35)
            };
            Hits++;
            LastChainDepth = 0;
            LastMultiplier = 1f;
            LastImpactKmh = speedKmh;
            LastImpactLabel = label;
            BankHit(points);
        }

        public void RegisterStunt(int points, string label)
        {
            if (WaitingForDriver || !AwardCityPropPoints || SimulationPaused || points <= 0) return;
            LastImpactKmh = 0f;
            LastChainDepth = 0;
            LastMultiplier = 1f;
            LastImpactLabel = label;
            Score += LastImpactScore = points;
            LastImpactRealtime = Time.realtimeSinceStartup;
        }

        private void BankHit(int points)
        {
            LastImpactScore = AwardCityPropPoints ? Streak.AddHit(Time.time, points) : points;
            Score += LastImpactScore;
            LastImpactRealtime = Time.realtimeSinceStartup;
        }

        internal void RegisterPatrolRam(Vector3 point, float closingSpeedKmh)
        {
            if (SimulationPaused) return;
            // VehicleImpactEffects handles the metal burst and audio on the
            // player's collision callback. This hit never banks a smash combo.
            RegisterDamage(point, closingSpeedKmh, Mathf.Clamp(closingSpeedKmh * .22f, 3f, 14f));
            PatrolRams++;
            LastImpactKmh = closingSpeedKmh;
            LastImpactLabel = "Police ram";
            LastImpactScore = LastChainDepth = 0;
            LastImpactRealtime = Time.realtimeSinceStartup;
        }

        // One armor-adjusted scuff per burst, without points or a camera kick.
        internal void RegisterPatrolShot(Vector3 point)
        {
            if (SimulationPaused) return;
            RegisterDamage(point, 25f, 4f);
            LastImpactLabel = "Police fire";
            LastImpactKmh = LastImpactScore = LastChainDepth = 0;
            LastImpactRealtime = Time.realtimeSinceStartup;
        }

        public void RegisterSceneryDamage(Vector3 point, float closingSpeedKmh)
        {
            if (SimulationPaused || closingSpeedKmh < 22f) return;
            RegisterDamage(point, closingSpeedKmh, (closingSpeedKmh - 15f) * .095f);
        }

        private void RegisterDamage(Vector3 point, float speedKmh, float amount)
        {
            var protection = GetComponent<VehicleGarage>()?.Current?.DamageReduction ?? 0f;
            Damage = Mathf.Min(100f, Damage + amount * (1f - protection));
            LastDamageKmh = speedKmh;
            LastDamagePoint = point;
            DamageRevision++;
        }

        private void KickLooseParts(Vector3 point, Vector3 direction, float impactKmh)
        {
            // Fender bumps can score and scuff the car without shedding a whole panel.
            if (impactKmh < 65f) return;
            var detachable = new List<Transform>();
            foreach (var part in GetComponentsInChildren<Transform>(true))
            {
                if (!part.name.StartsWith("Damage_", System.StringComparison.Ordinal) ||
                    part.name.StartsWith("Damage_Windshield_Crack", System.StringComparison.Ordinal))
                {
                    continue;
                }

                detachable.Add(part);
            }

            detachable.Sort((left, right) =>
                Vector3.Distance(left.position, point).CompareTo(Vector3.Distance(right.position, point)));
            var detachCount = Mathf.Clamp(1 + Mathf.FloorToInt((impactKmh - 65f) / 55f), 1, 3);
            for (var index = 0; index < Mathf.Min(detachCount, detachable.Count); index++)
            {
                var part = detachable[index];

                part.SetParent(null, true);
                if (part.GetComponent<Collider>() == null)
                {
                    var collider = part.gameObject.AddComponent<BoxCollider>();
                    // Imported panels can carry a centimetre-to-metre transform.
                    // Build the shape in the part's local coordinates rather than
                    // turning a one-unit box into a vehicle-sized (or larger) wall.
                    var hasBounds = false;
                    var localBounds = new Bounds();
                    foreach (var renderer in part.GetComponentsInChildren<Renderer>())
                    {
                        var world = renderer.bounds;
                        for (var corner = 0; corner < 8; corner++)
                        {
                            var worldCorner = world.center + Vector3.Scale(world.extents, new Vector3(
                                (corner & 1) == 0 ? -1 : 1, (corner & 2) == 0 ? -1 : 1, (corner & 4) == 0 ? -1 : 1));
                            var local = part.InverseTransformPoint(worldCorner);
                            if (!hasBounds) { localBounds = new Bounds(local, Vector3.zero); hasBounds = true; }
                            else localBounds.Encapsulate(local);
                        }
                    }
                    collider.center = localBounds.center;
                    collider.size = hasBounds ? localBounds.size : Vector3.one * 0.01f;
                    foreach (var ownCollider in GetComponentsInChildren<Collider>())
                        Physics.IgnoreCollision(collider, ownCollider, true);
                }

                var loose = part.GetComponent<Rigidbody>();
                if (loose == null)
                {
                    loose = part.gameObject.AddComponent<Rigidbody>();
                    loose.mass = 14f;
                    loose.interpolation = RigidbodyInterpolation.Interpolate;
                    loose.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                }

                loose.AddExplosionForce(impactKmh * 2.4f, point - direction * 0.35f, 3.2f, 0.3f, ForceMode.Impulse);
                Destroy(part.gameObject, 7f);
            }
        }

        private IEnumerator SlowMotionBurst(int chainDepth)
        {
            var depthScale = Mathf.Lerp(slowMotionScale, 0.34f, Mathf.Clamp01(chainDepth / 5f));
            var depthDuration = Mathf.Lerp(slowMotionSeconds, slowMotionSeconds * 0.72f, Mathf.Clamp01(chainDepth / 5f));
            _activeSlowMotionScale = depthScale;
            // StartCoroutine executes up to the first yield before assigning its handle.
            if (!SimulationPaused)
            {
                Time.timeScale = depthScale;
                Time.fixedDeltaTime = 0.02f * depthScale;
            }
            while (depthDuration > 0f)
            {
                yield return null;
                if (!SimulationPaused)
                {
                    depthDuration -= Time.unscaledDeltaTime;
                }
            }
            _slowMotionRoutine = null;
            ApplyTimeScale();
        }

    }
}
