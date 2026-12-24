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

        private void FixedUpdate()
        {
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

            var behind = observer != null ? Mathf.Max(CityRoadNetwork.MinZ+20, observer.position.z - 85f) : resetBehindZ;
            var ahead = observer != null ? Mathf.Min(CityRoadNetwork.MaxZ-20, observer.position.z + 150f) : resetAheadZ;
            if (next.z < behind)
            {
                next.z = ahead - Random.Range(0f, 16f);
                RecycleAt(next);
                return;
            }
            else if (next.z > ahead)
            {
                next.z = behind + Random.Range(0f, 12f);
                RecycleAt(next);
                return;
            }

            _body.MovePosition(next);
        }

        private void RecycleAt(Vector3 position)
        {
            _brakeUntil = 0;
            // MovePosition performs a continuous sweep. A long pool relocation
            // must teleport off camera instead, or it creates phantom road impacts.
            _body.position = position;
            CurrentCruiseSpeed = 0f;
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

        internal void PushAside(Rigidbody driver, ArcadeVehicleController controls) =>
            _deflection.Push(_body, driver, controls);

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
                if (!CityRoadNetwork.InsideWorld(position, 20f) ||
                    GeometryUtility.TestPlanesAABB(ViewPlanes, new Bounds(center, new Vector3(3, 4, 9))) ||
                    Physics.CheckBox(center, new Vector3(1.25f,.46f,4.5f), _startRotation, ~0, QueryTriggerInteraction.Ignore))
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
