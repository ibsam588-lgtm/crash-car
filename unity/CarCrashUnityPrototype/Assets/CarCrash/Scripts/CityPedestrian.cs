using UnityEngine;

namespace CarCrash
{
    [RequireComponent(typeof(Rigidbody), typeof(CapsuleCollider))]
    public sealed class CityPedestrian : MonoBehaviour
    {
        public Vector3 pointA, pointB;
        public float walkSpeed = 1.3f;
        public float sourceWalkSpeed = 1.3f;
        public AnimationClip walkClip;
        public Transform player;
        public float avenueCenterX;
        public bool Yielding { get; private set; }
        public bool IsDown { get; private set; }
        public bool IsLimping => !IsDown && Time.time < _limpUntil;
        public float DistanceWalked { get; private set; }
        public string LastObstacle { get; private set; }

        private Rigidbody _body;
        private Animation _animation;
        private PedestrianGait _gait;
        private PedestrianAppearance _appearance;
        internal Transform LeftFoot => _appearance?.LeftFoot;
        internal Transform RightFoot => _appearance?.RightFoot;
        private Renderer[] _renderers;
        private Rigidbody _carBody;
        private PedestrianRagdoll _ragdoll;
        private Vector3 _destination, _previous, _escape;
        private float _stumbleUntil, _limpUntil, _nextVisibility, _runUntil, _nextEscape;
        private float _turn, _turnPace, _nextLook, _passUntilZ, _passX, _blockedTime, _walkX;
        private bool _passing;
        private float Side => Mathf.Sign(pointA.x - avenueCenterX);
        private readonly RaycastHit[] _obstacles = new RaycastHit[12];
        private readonly Collider[] _turnArea = new Collider[4];
        private readonly Collider[] _laneFixtures = new Collider[12];

        private void Start()
        {
            _body = GetComponent<Rigidbody>();
            _animation = GetComponentInChildren<Animation>();
            if (player != null) _carBody = player.GetComponent<Rigidbody>();
            _destination = Vector3.Dot(transform.forward, pointB - pointA) > 0 ? pointB : pointA;
            _previous = transform.position;
            _walkX = pointA.x;
            if (_animation != null && walkClip != null)
            {
                _appearance = new PedestrianAppearance(transform, _animation);
                _gait = new PedestrianGait(_animation, walkClip, sourceWalkSpeed, _appearance);
                // The baked routes all face north. Give each block two-way
                // foot traffic without changing spawn positions or using Random.
                if (_appearance.Phase < .5f)
                {
                    _destination = _destination == pointB ? pointA : pointB;
                    _body.rotation = Quaternion.LookRotation(Vector3.ProjectOnPlane(_destination - _previous, Vector3.up));
                }
            }
            _renderers = GetComponentsInChildren<Renderer>();
        }

        private void FixedUpdate()
        {
            if (IsDown) return;
            var dt = Time.fixedDeltaTime;
            var position = _body.position;
            var travel = Vector3.ProjectOnPlane(position - _previous, Vector3.up).magnitude;
            DistanceWalked += travel;
            _previous = position;
            if (Time.time < _stumbleUntil) return;

            if (VehicleApproaching(_carBody, position))
            {
                if (Time.time >= _runUntil || (Time.time >= _nextEscape && (_escape - position).sqrMagnitude < .65f))
                {
                    _escape = EscapePoint(position);
                    _nextEscape = Time.time + .85f;
                }
                _runUntil = Time.time + 1.8f;
            }
            Yielding = Time.time < _runUntil;
            var heading = _body.rotation;
            var pace = (Yielding ? 4.25f : walkSpeed) * (IsLimping ? .46f : 1f);
            if (_appearance != null) pace *= _appearance.Pace;
            var direction = _destination == pointB ? 1f : -1f;
            var remaining = (_destination.z - position.z) * direction;
            var delta = _destination - position;
            if (Yielding)
            {
                _turn = 0f;
                _passing = false;
                delta = _escape - position;
            }
            else if (_turn == 0f)
            {
                if (remaining <= .6f)
                    BeginTurn(position, direction);
                else
                {
                    // Brake before the curve, then join the return lane over a
                    // few steps rather than drifting diagonally across the block.
                    pace = Mathf.Min(pace, Mathf.Sqrt(.7f + 6f * (remaining - .6f)));
                    delta.z = direction * Mathf.Min(remaining, 2.3f);
                    if (_passing && (_passUntilZ - position.z) * direction <= 0f) _passing = false;
                    if (!_passing && Time.time >= _nextLook)
                    {
                        _nextLook = Time.time + .18f;
                        _walkX = WalkingLine(position, direction);
                        if (CityStreetActor.TryFindOnWalk(position, direction, out var person))
                        {
                            if (!TryPass(position, person, direction) && Mathf.Abs(person.z - position.z) < 1.6f)
                                BeginTurn(position, direction);
                        }
                    }
                    if (_passing)
                    {
                        delta.x = _passX - position.x;
                        delta.z = direction * Mathf.Min(remaining, 1.15f);
                    }
                    else
                    {
                        // A gentle merge on the open walk, a quicker return from
                        // the passing lane before reaching another palm bed.
                        float approach = Mathf.Abs(position.x - avenueCenterX) < 10.9f ? .66f : 1.05f;
                        delta.x = Mathf.Clamp((_walkX - position.x) / approach, -.55f, .55f) * Mathf.Abs(delta.z);
                    }
                }
            }
            delta.y = 0;
            LastObstacle = "";
            float speed;
            if (_turn != 0f)
            {
                var yaw = Mathf.Clamp(_turn, -165f * dt, 165f * dt);
                heading = Quaternion.AngleAxis(yaw, Vector3.up) * heading;
                _turn -= yaw;
                speed = Mathf.Min(pace, _turnPace);
            }
            else speed = PedestrianGait.FacingSpeed(ref heading, delta, pace, Yielding ? 345f : 185f, dt);

            var forward = heading * Vector3.forward;
            if (speed > 0f && Blocked(position, forward, Yielding ? 1.3f : .9f, out var obstacle))
            {
                LastObstacle = obstacle.name;
                _blockedTime += dt;
                speed = 0f;
                if (Yielding && Time.time >= _nextEscape)
                {
                    _escape = EscapePoint(position);
                    _nextEscape = Time.time + .55f;
                }
                else if (!Yielding && _turn == 0f && _blockedTime > .45f)
                    BeginTurn(position, direction);
            }
            else _blockedTime = 0f;

            // Keep velocity aligned with the torso. Easing the two world axes
            // independently can carry a walker backwards as they turn away.
            var velocity = _body.linearVelocity;
            var along = Mathf.Max(0f, Vector3.Dot(velocity, forward));
            var acceleration = Yielding ? 10f : speed < along ? 6f : 3.6f;
            var stride = Mathf.MoveTowards(along, speed, acceleration * dt);
            _body.linearVelocity = forward * stride + Vector3.up * velocity.y;
            _body.MoveRotation(heading);
            // Use actual displacement so a foot braced against an obstacle
            // stops stepping even if the motor is still asking for motion.
            _gait?.SetSpeed(Mathf.Min(travel / dt, pace));
        }

        private float WalkingLine(Vector3 position, float direction)
        {
            // The baked lane fits beside a planter but hugs the storefront
            // for an entire block. Use the wider paving wherever it is clear.
            if (_animation == null || !_animation.enabled) return pointA.x;
            float side = Side;
            float lane = 11.14f + .17f * (_appearance?.Phase ?? .5f);
            var center = new Vector3(avenueCenterX + side * 11.05f, position.y + .78f,
                position.z + direction * 1.25f);
            int count = Physics.OverlapBoxNonAlloc(center, new Vector3(.69f, .72f, 3.55f), _laneFixtures,
                Quaternion.identity, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var fixture = _laneFixtures[i];
                if (fixture.attachedRigidbody == _body) continue;
                var bounds = fixture.bounds;
                if (bounds.max.y < position.y + .08f) continue;
                float edge = (bounds.center.x - avenueCenterX) * side + bounds.extents.x;
                float ahead = (bounds.center.z - position.z) * direction;
                float distance = Mathf.Abs(ahead) - bounds.extents.z;
                // Start moving over several strides before the obstruction.
                // Keep shoulders clear until the trailing foot is past it.
                float amount = ahead > 0 ? Mathf.InverseLerp(4.75f, 2f, distance)
                    : Mathf.InverseLerp(2.25f, .65f, distance);
                float space = Mathf.Min(edge + .51f, 11.94f);
                lane = Mathf.Max(lane, Mathf.SmoothStep(11.2f, space, amount));
            }
            return avenueCenterX + lane * side;
        }

        private void BeginTurn(Vector3 position, float direction)
        {
            _destination = direction > 0f ? pointA : pointB;
            _passing = false;
            _nextLook = 0f;
            _blockedTime = 0f;
            // A small walking semicircle where there is space. Shorten the
            // step to a pivot beside a planter or the curb.
            var sign = -Side * direction;
            var end = _body.rotation * Vector3.forward;
            var angle = Vector3.SignedAngle(end, -Vector3.forward * direction, Vector3.up);
            _turn = Mathf.Abs(angle) > 145f ? sign * Mathf.Repeat(angle * sign, 360f) : angle;
            var inside = position - Vector3.right * (Side * .33f) + Vector3.up * .8f;
            // Include the first steps after the turn. A clear arc alone can
            // put the walker directly in front of an adjacent planter.
            var clear = Mathf.Abs(position.x - avenueCenterX) > 11f &&
                HasClearance(inside, new Vector3(.61f, .7f, 1.85f));
            _turnPace = clear ? .86f : .08f;
        }

        private bool HasClearance(Vector3 center, Vector3 extent)
        {
            int count = Physics.OverlapBoxNonAlloc(center, extent, _turnArea, Quaternion.identity,
                ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
                if (_turnArea[i].attachedRigidbody != _body) return false;
            return true;
        }

        private bool TryPass(Vector3 position, Vector3 person, float direction)
        {
            // The performer stands just inside the normal walking line.
            // Check for low palm beds and seats before passing on the curb side.
            var lane = avenueCenterX + Side * 10.48f;
            var center = new Vector3(lane, position.y + .8f, person.z);
            // Reserve both the approach and the return to the walking line.
            // A planter just past the performer can otherwise trap a pedestrian
            // between a blocked exit and their own passing manoeuvre.
            const float passClearance = 1.25f;
            const float mergeDistance = 2.3f;
            const float brakingDistance = .9f;
            if (!HasClearance(center, new Vector3(.31f, .7f, passClearance + mergeDistance + brakingDistance)))
                return false;
            _passUntilZ = person.z + direction * passClearance;
            _passX = lane;
            _passing = true;
            return true;
        }

        private Vector3 EscapePoint(Vector3 position)
        {
            if (_carBody == null) return position;
            var start = Mathf.Min(pointA.z, pointB.z);
            var end = Mathf.Max(pointA.z, pointB.z);
            var threat = _carBody.position + Vector3.ProjectOnPlane(_carBody.linearVelocity, Vector3.up) * .38f;
            var side = Mathf.Sign(pointA.x - avenueCenterX);
            var away = Mathf.Sign(position.z - threat.z);
            var lane = Mathf.Abs(threat.x - avenueCenterX) < 11.25f ? 11.8f : 10.9f;
            var safest = position;
            var best = float.NegativeInfinity;
            for (var direction = -1; direction <= 1; direction += 2)
            {
                var z = Mathf.Clamp(position.z + direction * 7f, start, end);
                var point = new Vector3(avenueCenterX + side * lane, position.y, z);
                var delta = point - position;
                if (delta.sqrMagnitude < .65f || Blocked(position, delta, .7f, out _)) continue;
                var score = Vector3.Distance(threat, point) + (direction == away ? 1f : 0f)
                    + Vector3.Dot(transform.forward, delta.normalized) * .7f;
                if (score <= best) continue;
                best = score;
                safest = point;
            }
            return safest;
        }

        internal static bool VehicleApproaching(Rigidbody car,Vector3 position)
        {
            if(car==null)return false;
            var delta=Vector3.ProjectOnPlane(position-car.position,Vector3.up);
            var movement=Vector3.ProjectOnPlane(car.linearVelocity,Vector3.up);
            var speed=movement.magnitude;
            if(speed<1.6f)return false;
            var radius=Mathf.Min(22f,6.5f+speed*.40f);
            if(delta.sqrMagnitude>radius*radius||Vector3.Dot(delta,movement)<-.1f)return false;
            var reach=Mathf.Clamp(Vector3.Dot(delta,movement)/movement.sqrMagnitude,0f,1.25f);
            return (delta-movement*reach).sqrMagnitude<28f;
        }

        private bool Blocked(Vector3 position, Vector3 delta, float distance, out Collider obstacle)
        {
            obstacle = null;
            if (delta.sqrMagnitude < .06f) return false;
            var count = Physics.CapsuleCastNonAlloc(position + Vector3.up * .33f, position + Vector3.up * 1.35f, .24f,
                delta.normalized, _obstacles, distance, ~0, QueryTriggerInteraction.Ignore);
            for (var i = 0; i < count; i++)
            {
                var collider = _obstacles[i].collider;
                if (collider.attachedRigidbody == _body || collider.transform.IsChildOf(transform)) continue;
                if (collider.bounds.max.y < position.y + .1f) continue;
                obstacle = collider;
                return true;
            }
            return false;
        }

        private void Update()
        {
            if (!IsDown && Time.deltaTime > 0f) _appearance?.Restore();
        }

        private void LateUpdate()
        {
            if (IsDown && _ragdoll != null && _ragdoll.HasBody) _ragdoll.ApplyPose();
            else if (_animation != null && _animation.enabled) _appearance?.Look(player, Yielding);
            if (Time.unscaledTime < _nextVisibility || _renderers == null) return;
            _nextVisibility = Time.unscaledTime + 0.3f;
            var distance = player != null ? Vector3.Distance(transform.position, player.position) : 0f;
            foreach (var renderer in _renderers)
            {
                renderer.enabled = distance < 100f;
                renderer.shadowCastingMode = distance < 38f ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            _gait?.SetVisible(!IsDown && distance < 100f);
        }

        private void OnCollisionEnter(Collision collision)
        {
            if (IsDown || collision.rigidbody == null || collision.rigidbody.GetComponent<ArcadeVehicleController>() == null) return;
            var speed = collision.relativeVelocity.magnitude * 3.6f;
            if (speed < 3f) return;
            if (speed < 25f)
            {
                _stumbleUntil = Time.time + .48f;
                _limpUntil = Time.time + 5f;
                _gait?.SetSpeed(.2f);
                return;
            }

            IsDown = true;
            Yielding = false;
            var direction = Vector3.ProjectOnPlane(collision.rigidbody.linearVelocity, Vector3.up).normalized;
            if (direction.sqrMagnitude < .1f) direction = (transform.position - collision.rigidbody.position).normalized;
            var push = direction * Mathf.Clamp(speed * .07f, 1.5f, 6f) + Vector3.up * .45f;
            if (_animation != null)
            {
                _animation.enabled = false;
                _ragdoll = new PedestrianRagdoll(transform, _animation, push);
            }
            if (_ragdoll != null && _ragdoll.HasBody)
            {
                GetComponent<CapsuleCollider>().enabled = false;
                _body.isKinematic = true;
                return;
            }
            _body.constraints = RigidbodyConstraints.None;
            _body.linearVelocity = push;
            _body.angularVelocity = Vector3.Cross(Vector3.up, direction) * 2.6f;
        }
    }
}
