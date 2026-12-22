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
        private Collider[] _playerContacts;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _hull = GetComponent<Collider>();
            if (_hull != null) _originalMaterial = _hull.sharedMaterial;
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
            if (_released)
            {
                return false;
            }

            _released = true;
            _releasedAt = Time.time;
            ChainDepth = Mathf.Max(0, chainDepth);
            _body.isKinematic = false;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;

            var strikerVelocity = striker != null
                ? striker.linearVelocity
                : -collisionNormal * (impactKmh / 3.6f);
            var chainTransfer = impactVelocityTransfer * (ChainDepth > 0 ? 0.88f : 1f);
            var inheritedVelocity = Vector3.Lerp(velocity.normalized * CurrentCruiseSpeed, strikerVelocity, Mathf.Clamp01(chainTransfer));
            var impactMetersPerSecond = Mathf.Clamp(impactKmh / 3.6f, 3f, 48f);
            inheritedVelocity.x += chainLateralBias * impactMetersPerSecond * 0.34f;
            inheritedVelocity.y = Mathf.Clamp(inheritedVelocity.y, -0.3f, 0.4f);
            // The striker's velocity is already post-contact and can even be
            // pointing backwards. Use the actual closing speed to separate them.
            var away = ShoveClear(_body, striker, inheritedVelocity, impactMetersPerSecond);
            var impulseDirection = (away + Vector3.up * 0.08f).normalized;
            var impulse = impulseDirection * (_body.mass * impactMetersPerSecond * 0.065f);
            _body.AddForceAtPosition(impulse, contactPoint, ForceMode.Impulse);

            var spinSign = Mathf.Abs(chainLateralBias) > 0.05f
                ? Mathf.Sign(chainLateralBias)
                : (GetInstanceID() % 2 == 0 ? 1f : -1f);
            _body.AddTorque(
                new Vector3(impactMetersPerSecond * 0.008f, spinSign * impactMetersPerSecond * 0.08f, spinSign * impactMetersPerSecond * 0.018f) * _body.mass,
                ForceMode.Impulse);
            return true;
        }

        public void ReleaseForNudge(Rigidbody striker)
        {
            if(_released)return;
            _released=true;ChainDepth=0;_body.isKinematic=false;
            _releasedAt = Time.time;
            _body.collisionDetectionMode=CollisionDetectionMode.ContinuousDynamic;
            // A gentle push should roll a car, rather than drag a flat chassis box.
            var contact=GetComponent<BoxCollider>();
            if(striker.TryGetComponent<BoxCollider>(out var chassis))contact.sharedMaterial=chassis.sharedMaterial;
            ShoveClear(_body, striker, striker.linearVelocity * .65f, 3f);
        }

        internal static Vector3 ShoveClear(Rigidbody target, Rigidbody striker, Vector3 inherited, float speed)
        {
            var away = striker != null
                ? Vector3.ProjectOnPlane(target.worldCenterOfMass - striker.worldCenterOfMass, Vector3.up).normalized
                : target.transform.forward;
            if (away.sqrMagnitude < .01f) away = target.transform.forward;
            var side = Vector3.Cross(Vector3.up, away);
            // Deflect toward the outside of the avenue, or continue an existing skid.
            var across = Vector3.Dot(side, inherited);
            var offset = target.position.x - CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, target.position.x);
            var sign = Mathf.Abs(across) > 1f ? Mathf.Sign(across) :
                Mathf.Abs(offset * side.x) > .1f ? Mathf.Sign(offset * side.x) : (target.GetInstanceID() % 2 == 0 ? 1f : -1f);
            side *= sign;
            inherited += away * Mathf.Max(0, Mathf.Clamp(speed * .55f, 3f, 24f) - Vector3.Dot(inherited, away));
            var slide = Mathf.Clamp(speed * .43f, Mathf.Lerp(3f, 7.3f, Mathf.InverseLerp(3f, 12f, speed)), 11f);
            inherited += side * Mathf.Max(0, slide - Vector3.Dot(inherited, side));
            target.linearVelocity = Vector3.ClampMagnitude(inherited, 48f);
            return away;
        }

        private void ClearWreck()
        {
            var age = Time.time - _releasedAt;
            if (age < .25f) return;
            // Preserve the initial hit and subsequent car-to-car chains. Only the
            // player stops colliding with this wreck, so a pileup cannot pin them.
            if (_playerContacts == null && observer != null && _hull != null)
            {
                _playerContacts = observer.GetComponentsInChildren<Collider>();
                for (var i = 0; i < _playerContacts.Length; i++)
                {
                    var other = _playerContacts[i];
                    if (!other.enabled || Physics.GetIgnoreCollision(_hull, other)) _playerContacts[i] = null;
                    else Physics.IgnoreCollision(_hull, other, true);
                }
            }
            if (age < 5f && (age < 2.5f || _body.linearVelocity.sqrMagnitude > 1f)) return;
            if (observer != null)
            {
                // Rejoin the original lane beyond the player's immediate view,
                // using a teleport so CCD cannot manufacture another impact.
                for (var i = 0; i < 8; i++)
                {
                    var position = _startPosition;
                    var row = i / 2;
                    position.z = observer.position.z + (i % 2 == 0 ? 140f - row * 10f : -78f + row * 7f);
                    if (!CityRoadNetwork.InsideWorld(position, 20f) ||
                        Physics.CheckBox(position + Vector3.up * .85f, new Vector3(1.15f,.46f,3f),
                            _startRotation, ~0, QueryTriggerInteraction.Ignore)) continue;
                    ResetAt(position);
                    return;
                }
            }
            gameObject.SetActive(false);
        }

        public void ResetTraffic() => ResetAt(_startPosition);

        private void ResetAt(Vector3 position)
        {
            if (_playerContacts != null)
            {
                foreach (var other in _playerContacts)
                    if (other != null) Physics.IgnoreCollision(_hull, other, false);
                _playerContacts = null;
            }
            GetComponent<TrafficCrashVisual>()?.RestoreDamage();
            if (_hull != null) _hull.sharedMaterial = _originalMaterial;
            _launchAt = Time.time;
            _released = false;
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
