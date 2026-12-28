using UnityEngine;

namespace CarCrash
{
    [RequireComponent(typeof(MovingTrafficObstacle))]
    public sealed class TrafficImpactTarget : MonoBehaviour
    {
        public CrashScoring scoring;
        public Transform visualRoot;
        public float minimumImpactKmh = 16f;

        public bool IsReleased => _mover != null && _mover.IsReleased;
        public bool IsPatrol => _mover != null && _mover.IsPatrol;
        public int ChainDepth => _mover != null ? _mover.ChainDepth : 0;

        private MovingTrafficObstacle _mover;
        private TrafficCrashVisual _crashVisual;
        private float _nudgeSeconds;

        private void OnCollisionStay(Collision collision)
        {
            if (collision.rigidbody == null || !collision.rigidbody.TryGetComponent<ArcadeVehicleController>(out var player)) return;
            if (_mover.IsReleased)
            {
                _mover.PushAside(collision.rigidbody, player);
                return;
            }
            var direction = player.transform.forward * player.CurrentThrottle;
            var toTraffic = Vector3.ProjectOnPlane(transform.position - player.transform.position, Vector3.up);
            bool pushing = Mathf.Abs(player.CurrentThrottle) > .2f && player.CurrentBrake < .1f &&
                player.SpeedKmh < 14f && Vector3.Dot(direction.normalized, toTraffic.normalized) > .35f;
            _nudgeSeconds = pushing ? _nudgeSeconds + Time.fixedDeltaTime : 0;
            if (_nudgeSeconds > .18f) _mover.ReleaseForNudge(collision.rigidbody);
        }

        private void OnCollisionExit(Collision collision)
        {
            if (collision.rigidbody != null && collision.rigidbody.TryGetComponent<ArcadeVehicleController>(out _))
                _nudgeSeconds = 0;
        }

        private void Awake()
        {
            _mover = GetComponent<MovingTrafficObstacle>();
            _crashVisual = GetComponent<TrafficCrashVisual>();
            if (_crashVisual != null && _crashVisual.visualRoot == null)
            {
                _crashVisual.visualRoot = visualRoot;
            }
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (_mover == null || _mover.RecoveringRam || (_mover.IsReleased && !_mover.Nudged) || collision.rigidbody == null || collision.contactCount == 0)
            {
                return;
            }

            var player = collision.rigidbody.GetComponent<ArcadeVehicleController>();
            var sourceTraffic = collision.rigidbody.GetComponent<TrafficImpactTarget>();
            if (player == null && (sourceTraffic == null || !sourceTraffic.IsReleased || sourceTraffic._mover.Nudged))
            {
                return;
            }

            var contact = collision.GetContact(0);
            var center = TrafficDeflection.ContactCenter(collision);
            var impactKmh = TrafficDeflection.ClosingSpeed(collision);
            var relativeKmh = Mathf.Min(240f, collision.relativeVelocity.magnitude * 3.6f);
            // Only a committed rear strike is an attack. Reversing into a unit,
            // a glancing touch or a head-on crash still uses normal traffic rules.
            if (player != null && _mover.PatrolRamming && !_mover.IsReleased && impactKmh >= minimumImpactKmh &&
                Vector3.Dot(player.transform.forward, (player.transform.position - transform.position).normalized) > .72f)
            {
                _mover.ReleaseAfterRam(collision.rigidbody, impactKmh / 3.6f, contact.normal);
                _crashVisual?.ApplyImpact(center, collision.relativeVelocity, impactKmh, 0, contact.normal);
                scoring?.RegisterPatrolRam(center, impactKmh);
                return;
            }
            if (impactKmh < minimumImpactKmh || (player != null && scoring != null && impactKmh < scoring.minimumImpactKmh))
            {
                if (player != null && !_mover.IsReleased && player.CurrentBrake < .1f &&
                    (Mathf.Abs(player.CurrentThrottle) > .2f || relativeKmh >= 15f))
                {
                    _mover.ReleaseForNudge(collision.rigidbody, impactKmh / 3.6f, contact.normal);
                    if (relativeKmh > 25f)
                        _crashVisual?.ApplyImpact(center, collision.relativeVelocity, relativeKmh, 0, contact.normal);
                }
                return;
            }

            var chainDepth = player != null ? 0 : sourceTraffic.ChainDepth + 1;
            if (!_mover.ReleaseFromImpact(
                    collision.rigidbody,
                    center,
                    contact.normal,
                    impactKmh,
                    chainDepth))
            {
                return;
            }

            if (player != null && player.CurrentBrake < .2f)
            {
                if (player.CurrentThrottle >= 0f) PushTraffic(collision.rigidbody, contact, collision.relativeVelocity);
                if (Mathf.Abs(player.CurrentThrottle) > .2f)
                    RetainDrive(player, collision.rigidbody, Mathf.Sign(player.CurrentThrottle), contact, collision.relativeVelocity);
            }
            _crashVisual?.ApplyImpact(center, collision.relativeVelocity, relativeKmh, chainDepth, contact.normal);
            scoring?.RegisterTrafficImpact(this, center, collision.relativeVelocity, impactKmh, chainDepth);
        }

        // The first contact was resolved against a kinematic traffic body. Replace the
        // dead stop with the part of forward momentum a moving opponent would absorb.
        private void RetainDrive(ArcadeVehicleController player, Rigidbody striker, float direction, ContactPoint contact, Vector3 relative)
        {
            var axis = Vector3.ProjectOnPlane(striker.transform.forward, Vector3.up).normalized * direction;
            var alignment = Vector3.Dot(axis, (_mover.Body.worldCenterOfMass - striker.worldCenterOfMass).normalized);
            if (alignment < .72f || Mathf.Abs(Vector3.Dot(contact.normal, axis)) < .64f) return;
            float share = striker.mass / (striker.mass + _mover.Body.mass);
            float cruise = Vector3.Dot(_mover.velocity.normalized * _mover.CurrentCruiseSpeed, axis);
            float approach = Mathf.Min(48f, Mathf.Abs(Vector3.Dot(relative, axis)) + cruise);
            float minimum = Mathf.Clamp(approach * share * .63f, 0f, 17f);
            var outgoing = striker.linearVelocity;
            striker.linearVelocity = outgoing + axis * Mathf.Max(0f, minimum - Vector3.Dot(outgoing, axis));
            if (alignment > .95f)
            {
                striker.angularVelocity *= .38f;
                player.RememberStraightApproach();
            }
        }

        private void PushTraffic(Rigidbody striker, ContactPoint contact, Vector3 relativeVelocity)
        {
            var traffic = _mover.Body;
            var spec = striker.GetComponent<VehicleGarage>()?.Current;
            var push = spec?.trafficPush ?? 0f;
            var monster = spec?.id == "monster";
            if (push < .4f || traffic.mass > (monster ? 2450f : 1850f) || striker.mass < traffic.mass * 1.48f) return;

            var forward = Vector3.ProjectOnPlane(striker.transform.forward, Vector3.up).normalized;
            var toTraffic = Vector3.ProjectOnPlane(traffic.worldCenterOfMass - striker.worldCenterOfMass, Vector3.up);
            if (Vector3.Dot(forward, toTraffic.normalized) < .72f || Mathf.Abs(Vector3.Dot(forward, contact.normal)) < .62f)
                return;

            // Cruising traffic is kinematic until first impact. Use its speed and the
            // collision's approach speed to estimate how two moving bodies would share momentum.
            var closingSpeed = Mathf.Abs(Vector3.Dot(relativeVelocity, forward));
            var cruise = Vector3.Dot(_mover.velocity.normalized * _mover.CurrentCruiseSpeed, forward);
            var approaching = Mathf.Min(48f, closingSpeed + cruise);
            if (approaching < 3f) return;
            var sharedSpeed = (striker.mass * approaching + traffic.mass * cruise) / (striker.mass + traffic.mass);
            if (monster && closingSpeed * 3.6f > 43f)
                _crashVisual?.CrushShell(contact.point, Mathf.Lerp(.55f, 1f, Mathf.InverseLerp(43f, 122f, closingSpeed * 3.6f)));

            var outgoing = striker.linearVelocity;
            var retained = sharedSpeed * Mathf.Lerp(.52f, .91f, push) - Vector3.Dot(outgoing, forward);
            if (retained <= 0f) return;
            striker.linearVelocity = outgoing + forward * retained;

            // Let the heavy nose shoulder the car to the side instead of re-catching it next step.
            var trafficVelocity = traffic.linearVelocity;
            var forwardTransfer = Mathf.Max(0f, sharedSpeed - Vector3.Dot(trafficVelocity, forward)) * push;
            traffic.linearVelocity = Vector3.ClampMagnitude(trafficVelocity + forward * forwardTransfer, 48f);
        }
    }
}
