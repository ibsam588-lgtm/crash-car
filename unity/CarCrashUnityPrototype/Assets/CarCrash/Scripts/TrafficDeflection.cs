using UnityEngine;

namespace CarCrash
{
    // Shared by civilian traffic and the loose cars in Impact Run. The hull stays
    // solid for the entire skid, including any subsequent push from the driver.
    internal struct TrafficDeflection
    {
        private static readonly RaycastHit[] Hits = new RaycastHit[24];
        private Vector3 _side;
        private float _started;
        private float _nextProbe;
        private float _drift;

        public static Vector3 ContactCenter(Collision collision)
        {
            var center = Vector3.zero;
            for (var i = 0; i < collision.contactCount; i++)
                center += collision.GetContact(i).point;
            return center / Mathf.Max(1, collision.contactCount);
        }

        public static float ClosingSpeed(Collision collision)
        {
            var closing = 0f;
            for (var i = 0; i < collision.contactCount; i++)
                closing = Mathf.Max(closing, Mathf.Abs(Vector3.Dot(collision.relativeVelocity, collision.GetContact(i).normal)));
            return Mathf.Min(240f, closing * 3.6f);
        }

        // Sweep the actual footprint on both sides. Ignore the striker and the road
        // itself, but leave room for other cars, shop fronts and retaining walls.
        private static float Room(BoxCollider hull, Rigidbody striker, Vector3 direction)
        {
            var half = Vector3.Scale(hull.size, hull.transform.lossyScale) * .46f;
            half.y = Mathf.Min(half.y, .32f);
            var room = 3.6f;
            var count = Physics.BoxCastNonAlloc(hull.bounds.center, half, direction, Hits,
                hull.transform.rotation, room, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var hit = Hits[i];
                if (hit.collider == hull || hit.rigidbody == hull.attachedRigidbody ||
                    (striker != null && hit.rigidbody == striker) || hit.collider.bounds.max.y < hull.bounds.min.y + .21f)
                    continue;
                room = Mathf.Min(room, hit.distance);
            }
            return room;
        }

        private static Vector3 OpenSide(Rigidbody target, Rigidbody striker, Vector3 preferred)
        {
            if (!target.TryGetComponent<BoxCollider>(out var hull)) return preferred;
            float clearance = Room(hull, striker, preferred);
            if (clearance < 2.9f && Room(hull, striker, -preferred) > clearance + .55f) return -preferred;
            return preferred;
        }

        public Vector3 Begin(Rigidbody target, Rigidbody striker, Vector3 normal, Vector3 inherited, float speed, bool nudge = false)
        {
            var gap = striker != null ? target.worldCenterOfMass - striker.worldCenterOfMass : target.transform.forward;
            gap.y = 0;
            var away = Vector3.ProjectOnPlane(normal, Vector3.up).normalized;
            if (away.sqrMagnitude < .01f) away = gap.normalized;
            if (away.sqrMagnitude < .01f) away = Vector3.forward;
            if (Vector3.Dot(away, gap) < 0f) away = -away;

            var tangent = Vector3.Cross(Vector3.up, away);
            var offset = Vector3.Dot(gap, tangent);
            var lane = target.position.x - CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, target.position.x);
            var cross = Vector3.Dot(inherited, tangent);
            var preference = Mathf.Abs(offset) > .14f ? offset : Mathf.Abs(cross) > 1f ? cross : lane * tangent.x;
            _side = OpenSide(target, striker, tangent * Mathf.Sign(preference));
            _started = Time.time;
            _nextProbe = _started + .35f;

            // Glancing blows transfer only the closing component. A light parking
            // tap should roll the other car without a full-speed sideways launch.
            var glancing = striker != null && Mathf.Abs(Vector3.Dot(striker.transform.forward, away)) < .5f;
            float massFactor = Mathf.Clamp(Mathf.Sqrt(1510f / target.mass), .64f, 1.15f);
            float forward = nudge ? Mathf.Clamp(speed * .65f, .7f, 2.8f) : Mathf.Clamp(speed * .56f, 2.5f, 25f);
            float slide = nudge ? Mathf.Clamp(speed * .33f, .48f, 1.55f) : Mathf.Clamp(speed * .43f, 2.4f, 11f);
            if (glancing) slide *= .25f;
            _drift = slide * massFactor;
            inherited += away * Mathf.Max(0, forward * massFactor - Vector3.Dot(inherited, away));
            inherited += _side * Mathf.Max(0, _drift - Vector3.Dot(inherited, _side));
            target.linearVelocity = Vector3.ClampMagnitude(inherited, 48f);
            return away;
        }

        // Only help while the driver is actually pushing. Re-probe if a pile-up
        // closed the chosen route. No teleport, collision filter or repeated score.
        public void Push(Rigidbody target, Rigidbody driver, ArcadeVehicleController controls)
        {
            if (_side == Vector3.zero || Time.time - _started < .12f ||
                Mathf.Abs(controls.CurrentThrottle) < .2f || controls.CurrentBrake > .1f) return;
            var axis = Vector3.ProjectOnPlane(driver.transform.forward, Vector3.up).normalized * Mathf.Sign(controls.CurrentThrottle);
            var gap = target.worldCenterOfMass - driver.worldCenterOfMass;
            if (Vector3.Dot(axis, gap) < .25f) return;
            if (Time.time >= _nextProbe)
            {
                var side = Vector3.Cross(Vector3.up, axis);
                float offset = Vector3.Dot(gap, side);
                _side = OpenSide(target, driver, side * Mathf.Sign(Mathf.Abs(offset) > .25f ? offset : Vector3.Dot(_side, side)));
                _nextProbe = Time.time + .35f;
            }
            var velocity = target.linearVelocity;
            float dt = Time.fixedDeltaTime;
            var push = Mathf.Clamp(Vector3.Dot(driver.linearVelocity, axis) + 1.4f, 1.6f, 8f);
            float roll = Mathf.Clamp(2f + _drift * .38f, 2.35f, 5.5f);
            var delta = axis * Mathf.Clamp(push - Vector3.Dot(velocity, axis), 0, 9f * dt)
                      + _side * Mathf.Clamp(roll - Vector3.Dot(velocity, _side), 0, 14f * dt);
            target.AddForce(delta, ForceMode.VelocityChange);
        }
    }
}
