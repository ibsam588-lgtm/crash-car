using System;
using UnityEngine;

namespace CarCrash
{
    public sealed partial class StreetCompetition
    {
        private const float PinSeconds = 3f;
        private const float EscapeSeconds = 5f;
        private const float EscapeRange = 65f;
        private const float PinRange = 8f;
        private const float Ground = .035f;

        private sealed class Patrol
        {
            public CompetitionCar Car;
            public Vector3 Center, Offset;
            public Quaternion Heading;
            public bool Blocking;
            public float Speed;
            public float CheckSightAt;
            public bool HasSight;
            public MovingTrafficObstacle Mover => Car.PatrolBody;
        }

        // One new tactic per star. Positive distances intercept from ahead,
        // negative distances pursue from behind. Lanes are relative to the unit.
        private static readonly (string tactic, float spawn, float lane, float gap)[] Response =
        {
            ("Pursuit", -33f, .7f, 4.8f),
            ("Intercept", 56f, -2.5f, 5.2f),
            ("Flank", -49f, -3.5f, 7f),
            ("Roadblock", 43f, 2.7f, 5.5f),
            ("Armored SUV", -62f, 3.9f, 5.8f)
        };
        private readonly Patrol[] _patrols = new Patrol[Response.Length];
        private readonly RaycastHit[] _pathHits = new RaycastHit[16];
        private GarageVehicle _interceptor, _utility;
        private Rigidbody _driverBody;
        private CityBreakableRenderer _streets;
        private int _previousHits, _chaseHits, _active;
        private float _pinned, _unseen, _noticeUntil, _reinforcements;

        public int WantedLevel { get; private set; }
        public int PeakWanted { get; private set; }
        public int Escapes { get; private set; }
        public int EscapeCredits { get; private set; }
        public int Busts { get; private set; }
        public float EscapeProgress => _unseen / EscapeSeconds;
        public float BustProgress => _pinned / PinSeconds;

        public bool TryGetPursuer(int index, out Vector3 position)
        {
            position = default;
            if (index < 0 || index >= _active) return false;
            var mover = _patrols[index].Mover;
            if ((mover.IsReleased && !mover.Nudged) || !mover.isActiveAndEnabled) return false;
            position = mover.Body.position;
            return true;
        }

        private void PreparePatrol()
        {
            _previousHits = _game.scoring.Hits;
            _interceptor = Array.Find(_game.Garage.vehicles, car => car.id == "police");
            _utility = Array.Find(_game.Garage.vehicles, car => car.id == "suv");
            if (_interceptor == null) return;
            _driverBody = _game.vehicle.GetComponent<Rigidbody>();
            _streets = UnityEngine.Object.FindFirstObjectByType<CityBreakableRenderer>();
            _patrols[0] = CreateUnit(0);
        }

        private Patrol CreateUnit(int index)
        {
            bool heavy = index == Response.Length - 1 && _utility != null;
            var spec = heavy ? _utility : _interceptor;
            var car = new CompetitionCar(spec, "Patrol " + (index + 1), new Color(.045f, .084f, .135f));
            car.FitPatrol(spec, _game.scoring, heavy);
            car.PatrolBody.observer = _game.vehicle.transform;
            _game.CameraRig?.RegisterTraffic(car.PatrolBody);
            _streets?.RegisterTraffic(car.PatrolBody);
            car.Root.gameObject.SetActive(false);
            return new Patrol { Car = car };
        }

        private bool Dispatch(int index, Transform player)
        {
            var patrol = _patrols[index] ??= CreateUnit(index);
            var pose = PursuitRoad(player.position, player.forward, out var avenue);
            var direction = avenue ? Vector3.forward * Mathf.Sign(player.forward.z) : Vector3.right * Mathf.Sign(player.forward.x);
            var offset = Response[index].spawn;
            if (!CityRoadNetwork.InsideWorld(pose + direction * offset, 12f)) offset = -offset;
            patrol.Heading = Quaternion.LookRotation(offset > 0f ? -direction : direction);
            patrol.Blocking = index == 3 && offset > 0f;
            patrol.Offset = patrol.Heading * Vector3.right * Response[index].lane;
            // Search the lane instead of spawning inside a traffic body.
            for (int attempt = 0; attempt < 9; attempt++)
            {
                var delta = (attempt % 2 == 0 ? 1 : -1) * ((attempt + 1) / 2) * 5f;
                var center = pose + direction * (offset + delta);
                var spot = center + patrol.Offset;
                var heading = patrol.Blocking ? patrol.Heading * Quaternion.Euler(0f, -62f, 0f) : patrol.Heading;
                if (!CityRoadNetwork.InsideWorld(spot, 6f) || (spot - player.position).sqrMagnitude < 19f * 19f ||
                    Physics.CheckBox(spot + Vector3.up, new Vector3(1.13f,.65f,2.8f), heading,
                        ~0, QueryTriggerInteraction.Ignore)) continue;
                patrol.Center = center;
                patrol.Speed = patrol.Blocking ? 0f : 12f;
                patrol.CheckSightAt = 0f;
                patrol.Mover.DispatchPatrol(spot, heading);
                patrol.Car.Root.gameObject.SetActive(true);
                patrol.Car.Animate(0f, 0f);
                return true;
            }
            return false;
        }

        private void Pursue()
        {
            if (_interceptor == null) return;
            var player = _game.vehicle.transform;
            if (_previousHits < _game.scoring.Hits)
            {
                _chaseHits += _game.scoring.Hits - _previousHits;
                _previousHits = _game.scoring.Hits;
                var level = Mathf.Min(Response.Length, 1 + (_chaseHits - 1) / 2);
                if (level != WantedLevel) _reinforcements = 0f;
                WantedLevel = level;
                PeakWanted = Mathf.Max(PeakWanted, level);
                _unseen = _statusAt = 0f;
            }
            if (WantedLevel == 0)
            {
                if (Time.time >= _noticeUntil) Status = "";
                return;
            }
            if (_active < WantedLevel && Time.time >= _reinforcements)
            {
                while (_active < WantedLevel && Dispatch(_active, player)) _active++;
                _reinforcements = Time.time + .5f;
            }

            var nearest = float.MaxValue;
            var warning = Vector3.zero;
            var urgency = float.MaxValue;
            var onCourse = false;
            var threat = 0;
            for (var i = 0; i < _active; i++)
            {
                var unit = _patrols[i];
                if (!TryGetPursuer(i, out var position))
                {
                    unit.Car.Animate(unit.Mover.Body.linearVelocity.magnitude, Time.deltaTime);
                    continue;
                }
                unit.Car.Animate(unit.Mover.Nudged ? unit.Mover.Body.linearVelocity.magnitude : unit.Speed, Time.deltaTime);
                var delta = position - _driverBody.position;
                var separation = delta.magnitude;
                if (separation > EscapeRange || !SeesDriver(unit, delta, separation)) continue;
                nearest = Mathf.Min(nearest, separation);
                // A nearby tail should not hide an imminent head-on collision.
                // Rank actual crossing paths ahead of proximity alone.
                var closing = _driverBody.linearVelocity - (unit.Mover.Nudged ? unit.Mover.Body.linearVelocity : unit.Mover.velocity);
                var seconds = Vector3.Dot(delta, closing) / Mathf.Max(1f, closing.sqrMagnitude);
                var risk = seconds > 0f && seconds < 1.55f && (delta - closing * seconds).sqrMagnitude < 6.25f;
                var priority = risk ? seconds - 2f : separation;
                if (priority >= urgency) continue;
                urgency = priority;
                warning = delta;
                onCourse = risk;
                threat = i;
            }

            // A shoulder or parking lot is not cover. Start the escape clock only
            // after dispatch, when every unit is distant, disabled or out of sight.
            _unseen = _active > 0 && nearest > EscapeRange ? _unseen + Time.deltaTime : 0f;
            var trapped = nearest < PinRange && _game.vehicle.SpeedKmh < 13f;
            _pinned = trapped ? _pinned + Time.deltaTime : 0f;
            if (_pinned >= PinSeconds || _unseen >= EscapeSeconds)
            {
                EndPursuit(_pinned >= PinSeconds);
                return;
            }
            if (Time.time < _statusAt) return;
            _statusAt = Time.time + .15f;
            var angle = Vector3.SignedAngle(player.forward, warning, Vector3.up);
            var bearing = Mathf.Abs(angle) < 42f ? "Ahead" : Mathf.Abs(angle) > 138f ? "Behind" :
                angle > 0f ? "Right" : "Left";
            var unitName = threat == 3 && !_patrols[threat].Blocking ? "Backup" : Response[threat].tactic;
            Status = _active == 0 ? "Police responding"
                : trapped ? $"Drive! Bust in {Mathf.CeilToInt(PinSeconds - _pinned)}s"
                : _unseen > 0f ? $"Escaping   •   {Mathf.CeilToInt(EscapeSeconds - _unseen)}s"
                : $"{(onCourse ? "Watch out!" : unitName)}   •   {bearing} {Mathf.RoundToInt(warning.magnitude)} m";
        }

        private bool SeesDriver(Patrol unit, Vector3 delta, float distance)
        {
            if (Time.time < unit.CheckSightAt) return unit.HasSight;
            unit.CheckSightAt = Time.time + .12f;
            unit.HasSight = true;
            // Buildings can hide the driver. A passing traffic body or a low curb
            // must not repeatedly reset an arrest or grant an escape.
            var count = Physics.RaycastNonAlloc(_driverBody.position + Vector3.up * 1.25f,
                delta.normalized, _pathHits, distance, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = _pathHits[i];
                if (hit.rigidbody != null || hit.collider.bounds.size.y < 1.3f) continue;
                unit.HasSight = false;
                break;
            }
            return unit.HasSight;
        }

        internal void StepPatrolPhysics()
        {
            if (_active == 0) return;
            var target = PursuitRoad(_driverBody.position, _driverBody.rotation * Vector3.forward, out _);
            for (int i = 0; i < _active; i++)
            {
                var unit = _patrols[i];
                if (unit.Mover.IsReleased)
                {
                    if (!unit.Mover.ResumeNudgedPatrol()) continue;
                    var body = unit.Mover.Body;
                    unit.Heading = Quaternion.Euler(0f, body.rotation.eulerAngles.y, 0f);
                    unit.Center = PursuitRoad(body.position, unit.Heading * Vector3.forward, out _);
                    unit.Offset = body.position - unit.Center;
                    unit.Speed = Mathf.Max(0f, Vector3.Dot(unit.Mover.velocity, unit.Heading * Vector3.forward));
                    unit.Blocking = false;
                }
                Follow(unit, i, target, Time.fixedDeltaTime);
            }
        }

        private void Follow(Patrol unit, int index, Vector3 target, float dt)
        {
            // The fourth unit holds a diagonal barrier in the opposing lanes
            // until the player passes it or turns down a different road.
            if (unit.Blocking)
            {
                var approach = unit.Heading * Vector3.forward;
                var delta = target - unit.Center;
                if (Vector3.Dot(delta, approach) >= -5f && Vector3.Cross(approach, delta).sqrMagnitude < 64f) return;
                unit.Blocking = false;
                unit.Heading = unit.Mover.Body.rotation;
            }
            var next = NextJunction(unit.Center, target);
            var toCorner = next - unit.Center;
            var remaining = toCorner.magnitude;
            var rotation = unit.Heading;
            var travel = 0f;
            if (remaining > .001f)
            {
                var desired = Quaternion.LookRotation(toCorner);
                rotation = Quaternion.RotateTowards(rotation, desired, 230f * dt);
                var lastLeg = next == target;
                var gap = lastLeg ? Response[index].gap : 0f;
                var cornerSpeed = lastLeg ? Mathf.Max(0f, Vector3.Dot(_driverBody.linearVelocity, toCorner.normalized)) : 9f;
                var limit = Mathf.Sqrt(cornerSpeed * cornerSpeed + 32f * Mathf.Max(0f, remaining - gap));
                var speed = Mathf.Min(21f + 3.8f * WantedLevel, limit);
                if (Quaternion.Angle(rotation, desired) > 55f) speed = 0f;
                unit.Speed = Mathf.MoveTowards(unit.Speed, speed, (speed < unit.Speed ? 18f : 8f) * dt);
                travel = Mathf.Min(unit.Speed * dt, Mathf.Max(0f, remaining - gap));
            }
            unit.Heading = rotation;
            var goal = rotation * Vector3.right * Response[index].lane;
            // Close in behind the driver's actual lane. Never sidestep a ram.
            if (index == 0 && next == target)
            {
                var side = rotation * Vector3.right;
                // Use the width of the road on the final approach. With a fixed
                // centre-lane offset the tail stopped just outside arrest range.
                var shoulder = (Mathf.Abs(side.x) > .7f
                    ? CityRoadNetwork.AvenueHalfWidth : CityRoadNetwork.CrossStreetHalfWidth) - 1.35f;
                goal = side * Mathf.Clamp(Vector3.Dot(_driverBody.position - target, side), -shoulder, shoulder);
            }
            var center = Vector3.MoveTowards(unit.Center, next, travel);
            var offset = Vector3.MoveTowards(unit.Offset, goal, dt * 3.5f);
            var step = center + offset - unit.Center - unit.Offset;
            // Keep the player out of this filter so their contacts reach PhysX.
            if (step.sqrMagnitude > .000001f && PathBlocked(unit, rotation, step))
            {
                center = unit.Center;
                offset = unit.Offset;
            }
            unit.Speed = (center - unit.Center).magnitude / dt;
            unit.Center = center;
            unit.Offset = offset;
            unit.Mover.DrivePatrol(center + offset, rotation);
        }

        private bool PathBlocked(Patrol unit, Quaternion rotation, Vector3 step)
        {
            var body = unit.Mover.Body;
            var count = Physics.BoxCastNonAlloc(body.position + Vector3.up * .75f,
                new Vector3(.85f, .42f, 2.17f), step.normalized, _pathHits, rotation,
                step.magnitude + .14f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var other = _pathHits[i].rigidbody;
                // The same walls that hide the player must stop a kinematic patrol.
                if (other == null)
                {
                    if (_pathHits[i].collider.bounds.size.y >= 1.3f) return true;
                    continue;
                }
                if (other == body || other == _driverBody ||
                    !other.TryGetComponent<MovingTrafficObstacle>(out _)) continue;
                if (Vector3.Dot(other.position - body.position, step) > 0f) return true;
            }
            return false;
        }

        private void EndPursuit(bool caught)
        {
            for (var i = 0; i < _active; i++)
            {
                var patrol = _patrols[i];
                if (!patrol.Mover.IsReleased || patrol.Mover.Nudged) patrol.Car.Root.gameObject.SetActive(false);
                // Leave wrecks solid until the next dispatch, even after an escape.
            }
            var reward = 80 + (WantedLevel - 1) * 30;
            _chaseHits = _active = WantedLevel = 0;
            _pinned = _unseen = 0f;
            _noticeUntil = Time.time + 4f;
            if (!caught)
            {
                Escapes++;
                EscapeCredits += reward;
                Status = $"Escaped   •   +{reward} CR";
                return;
            }
            Busts++;
            Status = "Busted   •   25 CR fine on this drive";
        }

        // While crossing an intersection, stay on the current street until the
        // driver actually turns. Snapping to the closer road makes patrols zigzag.
        private static Vector3 PursuitRoad(Vector3 point, Vector3 forward, out bool avenue)
        {
            var x = CityRoadNetwork.Nearest(CityRoadNetwork.NavigationRoadX, point.x);
            var z = CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, point.z);
            var dx = Mathf.Abs(x - point.x);
            var dz = Mathf.Abs(z - point.z);
            avenue = dx <= CityRoadNetwork.AvenueHalfWidth && dz <= CityRoadNetwork.CrossStreetHalfWidth
                ? Mathf.Abs(forward.z) >= Mathf.Abs(forward.x) : dx <= dz;
            return avenue ? new Vector3(x, Ground, point.z) : new Vector3(point.x, Ground, z);
        }

        // Both endpoints lie on the city grid. Two perpendicular roads share
        // one junction. Parallel roads need the cheapest connecting cross street.
        internal static Vector3 NextJunction(Vector3 from, Vector3 target)
        {
            var x = CityRoadNetwork.Nearest(CityRoadNetwork.NavigationRoadX, from.x);
            var z = CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, from.z);
            var avenue = Mathf.Abs(from.x - x) < .001f;
            var street = Mathf.Abs(from.z - z) < .001f;
            if (avenue && target.x == x || street && target.z == z) return target;
            if (street && CityRoadNetwork.Nearest(CityRoadNetwork.NavigationRoadX, target.x) == target.x)
                return new Vector3(target.x, Ground, z);
            if (avenue && CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, target.z) == target.z)
                return new Vector3(x, Ground, target.z);
            return avenue
                ? new Vector3(x, Ground, Connector(CityRoadNetwork.CrossStreetZ, from.z, target.z))
                : new Vector3(Connector(CityRoadNetwork.NavigationRoadX, from.x, target.x), Ground, z);
        }

        private static float Connector(float[] roads, float start, float end)
        {
            var cost = float.MaxValue;
            var best = roads[0];
            foreach (var road in roads)
            {
                var distance = Mathf.Abs(start - road) * 1.01f + Mathf.Abs(end - road);
                if (distance >= cost) continue;
                best = road;
                cost = distance;
            }
            return best;
        }
    }
}
