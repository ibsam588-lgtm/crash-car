using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class MovingTrafficObstacle : MonoBehaviour
    {
        public Vector3 velocity = new(0f, 0f, -5f);
        public float resetBehindZ = -24f;
        public float resetAheadZ = 92f;
        public float laneJitter = 0.25f;
        public float swaySpeed = 0.8f;
        public float impactVelocityTransfer = 0.68f;
        public float chainLateralBias;
        public float launchDelaySeconds = 5.6f;
        public Transform observer;

        public bool IsReleased => _released;
        public bool IsPatrol { get; private set; }
        internal bool PatrolRamming { get; set; }
        internal bool RecoveringRam { get; private set; }
        public bool IsCruising => !_released && Time.time >= _launchAt;
        public float CurrentCruiseSpeed { get; private set; }
        private float _brakeUntil;
        public bool Braking => IsCruising && (CurrentCruiseSpeed < .2f || Time.time < _brakeUntil);
        public int ChainDepth { get; private set; }
        public Rigidbody Body => _body;

        private Rigidbody _body;
        private Vector3 _startPosition;
        private Quaternion _startRotation;
        private bool _released;
        private float _phase;
        private float _launchAt;
        private float _releasedAt;
        private Collider _hull;
        private PhysicsMaterial _originalMaterial;
        private TrafficDeflection _deflection;
        private float _hiddenSince, _checkAt;
        private static readonly Plane[] ViewPlanes = new Plane[6];
        private static readonly List<Vector3> ReservedSpawns = new(24);
        private static double _reservationTick;
        private const float EndMargin = 12f;
        public bool Nudged { get; private set; }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _hull = GetComponent<Collider>();
            if (_hull != null) _originalMaterial = _hull.sharedMaterial;
            // Imported traffic uses a shortened collision box around the bodywork.
            // Its lower face must reach the tyre contact plane when gravity takes over.
            if (_hull is BoxCollider box && TryGetComponent<TrafficWheelAnimator>(out _))
            {
                var clearance = Mathf.Max(0f, box.center.y - box.size.y * .5f);
                box.center -= Vector3.up * (.5f * clearance);
                box.size += Vector3.up * clearance;
            }
            _body.isKinematic = true;
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _startPosition = transform.position;
            _startRotation = transform.rotation;
            _phase = Random.value * Mathf.PI * 2f;
            _launchAt = Time.time + launchDelaySeconds;

            if (GetComponent<TrafficCrashVisual>() != null)
                VehicleCabinOccupant.InstallTraffic(transform, velocity, _body.mass);
        }

        // Pursuit supplies a road path on physics ticks. After contact, the
        // shared traffic impact code owns momentum, dents and lane clearance.
        internal void DispatchPatrol(Vector3 position, Quaternion heading)
        {
            IsPatrol = true;
            // Enabling a pooled rigidbody imports its Transform pose. Set both
            // before the first MovePosition to avoid sweeping through the city.
            transform.SetPositionAndRotation(position, heading);
            ResetAt(position);
            _body.rotation = heading;
            velocity = Vector3.zero;
        }

        internal void DrivePatrol(Vector3 position, Quaternion rotation)
        {
            if (_released) return;
            velocity = (position - _body.position) / Time.fixedDeltaTime;
            CurrentCruiseSpeed = velocity.magnitude;
            _body.MovePosition(position);
            _body.MoveRotation(rotation);
        }

        // A parking tap transfers momentum just like civilian traffic. Give
        // PhysX time to clear the bumper, then continue from the actual pose.
        // Never reset or move a patrol while the player is still pushing it.
        internal bool ResumeNudgedPatrol()
        {
            if (!IsPatrol || !Nudged || Time.time - _releasedAt < .85f ||
                Time.time - _lastPushAt < .24f || (!RecoveringRam && _body.linearVelocity.sqrMagnitude > 36f) ||
                Vector3.Dot(transform.up, Vector3.up) < .9f || _body.position.y > .32f)
                return false;
            _released = Nudged = RecoveringRam = false;
            _deflection = default;
            _hull.sharedMaterial = _originalMaterial;
            velocity = _body.linearVelocity;
            CurrentCruiseSpeed = velocity.magnitude;
            _body.linearVelocity = _body.angularVelocity = Vector3.zero;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _body.isKinematic = true;
            return true;
        }

        private void FixedUpdate()
        {
            if (IsPatrol) return;
            if (_released)
            {
                ClearWreck();
                return;
            }

            if (Time.time < _launchAt)
            {
                _body.MovePosition(_startPosition);
                _body.MoveRotation(_startRotation);
                return;
            }

            var heading = velocity.sqrMagnitude > 0.01f ? velocity.normalized : transform.forward;
            var targetSpeed = velocity.magnitude;
            var box = GetComponent<BoxCollider>();
            var halfLength = box != null ? box.size.z * 0.5f : 2.4f;
            var halfWidth = box != null ? box.size.x * 0.4f : 0.85f;
            targetSpeed = CityTrafficSignals.LimitAvenueSpeed(_body.position, heading, halfLength, CurrentCruiseSpeed, targetSpeed);
            if (observer != null)
            {
                // A visible car at the end of the map waits for a clear return lane.
                var room = heading.z > 0f ? CityRoadNetwork.MaxZ - _body.position.z : _body.position.z - CityRoadNetwork.MinZ;
                targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0f, room - EndMargin) * 1.4f);
            }
            var lookDistance = Mathf.Max(5f, targetSpeed * 1.4f);
            var origin = _body.position + Vector3.up * 0.7f + heading * (halfLength + 0.15f);
            foreach (var hit in Physics.BoxCastAll(origin, new Vector3(halfWidth, 0.4f, 0.1f), heading,
                Quaternion.LookRotation(heading), lookDistance, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider.attachedRigidbody == _body || hit.collider is MeshCollider) continue;
                // Kinematic traffic must brake for a stopped player or another car,
                // rather than driving through it with effectively infinite mass.
                targetSpeed = Mathf.Min(targetSpeed, Mathf.Max(0, hit.distance - 2.2f) * 0.7f);
            }
            if (targetSpeed < CurrentCruiseSpeed - .08f) _brakeUntil = Time.time + .21f;
            CurrentCruiseSpeed = Mathf.MoveTowards(CurrentCruiseSpeed, targetSpeed,
                (targetSpeed < CurrentCruiseSpeed ? 14f : 2.8f) * Time.fixedDeltaTime);
            var next = _body.position + heading * (CurrentCruiseSpeed * Time.fixedDeltaTime);
            next.x = _startPosition.x + Mathf.Sin(Time.time * swaySpeed + _phase) * laneJitter;

            // Put the longer approach in front of the driver, whichever way they face.
            var behind = resetBehindZ;
            var ahead = resetAheadZ;
            if (observer != null)
            {
                var south = observer.forward.z < 0f;
                behind = Mathf.Max(CityRoadNetwork.MinZ + 20f, observer.position.z - (south ? 168f : 85f));
                ahead = Mathf.Min(CityRoadNetwork.MaxZ - 20f, observer.position.z + (south ? 85f : 168f));
            }
            if ((next.z < behind || next.z > ahead) && TryRecycle(behind, ahead, next.z < behind)) return;

            _body.MovePosition(next);
        }

        private bool TryRecycle(float behind, float ahead, bool fromSouth)
        {
            if (Time.time < _checkAt) return false;
            _checkAt = Time.time + .3f;
            var camera = observer != null ? Camera.main : null;
            if (camera != null) GeometryUtility.CalculateFrustumPlanes(camera, ViewPlanes);
            if (!OutsidePlay(_body.position, camera)) return false;

            var position = _startPosition;
            var inset = 4f + _phase;
            for (var i = 0; i < 6; i++, inset += 10f)
            {
                if (inset >= ahead - behind) break;
                position.z = fromSouth ? ahead - inset : behind + inset;
                if (!OutsidePlay(position, camera) || !TryReserveLane(position)) continue;
                // MovePosition sweeps the intervening road and creates phantom impacts.
                _body.position = position;
                _brakeUntil = 0f;
                CurrentCruiseSpeed = 0f;
                return true;
            }
            // Keep driving or braking normally when there is no safe entry.
            return false;
        }

        private bool OutsidePlay(Vector3 position, Camera camera)
        {
            if (observer == null) return true;
            var delta = position - observer.position;
            delta.y = 0f;
            // Even behind the camera a nearby car could drop onto a reversing driver.
            if (delta.sqrMagnitude < 36f * 36f) return false;
            return camera == null || delta.sqrMagnitude >= 145f * 145f ||
                !GeometryUtility.TestPlanesAABB(ViewPlanes, new Bounds(position + Vector3.up, new Vector3(3f, 4f, 9f)));
        }

        private bool TryReserveLane(Vector3 position)
        {
            if (!CityRoadNetwork.InsideWorld(position, 20f)) return false;
            // Rigidbody teleports can share a physics step before the broad phase
            // sees them. Reserve the full vehicle length plus a braking gap now.
            if (_reservationTick != Time.fixedTimeAsDouble)
            {
                _reservationTick = Time.fixedTimeAsDouble;
                ReservedSpawns.Clear();
            }
            foreach (var slot in ReservedSpawns)
                if (Mathf.Abs(position.x - slot.x) < 2.8f && Mathf.Abs(position.z - slot.z) < 8f) return false;
            if (Physics.CheckBox(position + Vector3.up * .95f, new Vector3(1.35f, .78f, 5.2f),
                _startRotation, ~0, QueryTriggerInteraction.Ignore)) return false;
            ReservedSpawns.Add(position);
            return true;
        }

        public bool ReleaseFromImpact(
            Rigidbody striker,
            Vector3 contactPoint,
            Vector3 collisionNormal,
            float impactKmh,
            int chainDepth)
        {
            if (_released && !Nudged)
            {
                return false;
            }

            var previous = Nudged ? _body.linearVelocity : velocity.normalized * CurrentCruiseSpeed;
            Nudged = false;
            _released = true;
            _hiddenSince = _checkAt = 0f;
            _releasedAt = Time.time;
            ChainDepth = Mathf.Max(0, chainDepth);
            _body.isKinematic = false;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var strikerVelocity = striker != null
                ? striker.linearVelocity
                : -collisionNormal * (impactKmh / 3.6f);
            var chainTransfer = impactVelocityTransfer * (ChainDepth > 0 ? 0.88f : 1f);
            var normal = Vector3.ProjectOnPlane(collisionNormal, Vector3.up).normalized;
            var inheritedVelocity = previous + Vector3.Project(strikerVelocity - previous, normal) * Mathf.Clamp01(chainTransfer);
            var impactMetersPerSecond = Mathf.Clamp(impactKmh / 3.6f, 3f, 48f);
            inheritedVelocity.x += chainLateralBias * impactMetersPerSecond * 0.34f;
            inheritedVelocity.y = Mathf.Clamp(inheritedVelocity.y, -0.3f, 0.4f);
            // The striker's velocity is already post-contact and can even be
            // pointing backwards. Use the actual closing speed to separate them.
            var away = _deflection.Begin(_body, striker, collisionNormal, inheritedVelocity, impactMetersPerSecond);
            var impulseDirection = (away + Vector3.up * 0.08f).normalized;
            var impulse = impulseDirection * (_body.mass * impactMetersPerSecond * 0.065f);
            _body.AddForceAtPosition(impulse, contactPoint, ForceMode.Impulse);

            // An off-centre hit turns the car around the contact point. Avoid
            // arbitrary spin on square hits and let the chassis settle naturally.
            var arm = contactPoint - _body.worldCenterOfMass;
            float yaw = Vector3.Dot(Vector3.Cross(arm, away), Vector3.up);
            _body.AddTorque(Vector3.up * (Mathf.Clamp(yaw, -1f, 1f) * impactMetersPerSecond * .065f),
                ForceMode.VelocityChange);
            return true;
        }

        public void ReleaseForNudge(Rigidbody striker, float closingSpeed = 1f, Vector3 normal = default)
        {
            if (_released || striker == null) return;
            _released = Nudged = true;
            ChainDepth = 0;
            _releasedAt = Time.time;
            _hiddenSince = _checkAt = 0f;
            _body.isKinematic = false;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            if (_hull != null && striker.TryGetComponent<BoxCollider>(out var chassis))
                _hull.sharedMaterial = chassis.sharedMaterial;
            _deflection.Begin(_body, striker, normal, velocity.normalized * CurrentCruiseSpeed, closingSpeed, true);
        }

        // Solve the bumper impact along the patrol's travel direction. A
        // parking nudge alone would send the faster car skidding backwards.
        internal void ReleaseAfterRam(Rigidbody driver, float closingSpeed, Vector3 normal)
        {
            var axis = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            var approach = Vector3.Dot(velocity, axis);
            ReleaseForNudge(driver, closingSpeed, normal);
            RecoveringRam = true;
            PatrolRamming = false;
            var driverShare = driver.mass / (driver.mass + _body.mass);
            var shared = approach - closingSpeed * driverShare;
            var rebound = closingSpeed * .22f;
            driver.linearVelocity += axis * (shared + rebound * (1f - driverShare) - Vector3.Dot(driver.linearVelocity, axis));
            _body.linearVelocity += axis * (shared - rebound * driverShare - Vector3.Dot(_body.linearVelocity, axis));
        }

        private float _lastPushAt;
        internal void PushAside(Rigidbody driver, ArcadeVehicleController controls)
        {
            if (Nudged && Mathf.Abs(controls.CurrentThrottle) > .2f && controls.CurrentBrake < .1f)
                _lastPushAt = Time.time;
            _deflection.Push(_body, driver, controls);
        }

        private void ClearWreck()
        {
            // Keep damage in the scene as long as it can be seen. Do the visibility
            // and lane checks a few times a second, not every physics tick.
            if (observer == null || _hull == null || Time.time < _checkAt || Time.time - _releasedAt < 2.5f) return;
            _checkAt = Time.time + .2f;
            var camera = Camera.main;
            if (camera == null) return;
            GeometryUtility.CalculateFrustumPlanes(camera, ViewPlanes);
            var bounds = _hull.bounds;
            bounds.Expand(1.2f);
            if (bounds.SqrDistance(observer.position) < 14f * 14f || GeometryUtility.TestPlanesAABB(ViewPlanes, bounds))
            {
                _hiddenSince = 0f;
                return;
            }
            if (_hiddenSince == 0f) _hiddenSince = Time.time;
            if (Time.time - _hiddenSince < .45f) return;
            for (var i = 0; i < 8; i++)
            {
                var position = _startPosition;
                var row = i / 2;
                position.z = observer.position.z + (i % 2 == 0 ? 140f - row * 10f : -78f + row * 7f);
                var center = position + Vector3.up * .85f;
                if (GeometryUtility.TestPlanesAABB(ViewPlanes, new Bounds(center, new Vector3(3, 4, 9))) ||
                    !TryReserveLane(position))
                    continue;
                ResetAt(position);
                return;
            }
            // If every slot is occupied, keep the car in the pool and try again.
            _checkAt = Time.time + .8f;
        }

        public void ResetTraffic() => ResetAt(_startPosition);

        private void ResetAt(Vector3 position)
        {
            PatrolRamming = RecoveringRam = false;
            Nudged = false;
            _deflection = default;
            GetComponent<TrafficCrashVisual>()?.RestoreDamage();
            if (_hull != null) _hull.sharedMaterial = _originalMaterial;
            _launchAt = Time.time;
            _released = false;
            _brakeUntil = 0;
            CurrentCruiseSpeed = 0f;
            ChainDepth = 0;
            if (!_body.isKinematic)
            {
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
            }
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            _body.isKinematic = true;
            _body.position = position;
            _body.rotation = _startRotation;
        }
    }
}
