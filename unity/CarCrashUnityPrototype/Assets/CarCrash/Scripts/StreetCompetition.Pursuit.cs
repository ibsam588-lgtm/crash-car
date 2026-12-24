using System;
using UnityEngine;

namespace CarCrash
{
    public sealed partial class StreetCompetition
    {
        private const float PinSeconds = 3f;
        private const float EscapeSeconds = 5f;
        private const float Ground = .035f;

        private sealed class Patrol
        {
            public CompetitionCar Car;
            public Vector3 Center, Offset, YieldOffset;
            public Quaternion Heading;
            public float Speed, YieldUntil, SkidAngle;
        }

        private readonly Patrol[] _patrols = new Patrol[3];
        private GarageVehicle _interceptor;
        private Rigidbody _driverBody;
        private int _previousHits, _chaseHits, _active;
        private float _pinned, _unseen, _noticeUntil;

        public int WantedLevel { get; private set; }
        public int PeakWanted { get; private set; }
        public int Escapes { get; private set; }
        public int Busts { get; private set; }

        private void PreparePatrol()
        {
            _previousHits = _game.scoring.Hits;
            _interceptor = Array.Find(_game.Garage.vehicles, car => car.id == "police");
            if (_interceptor == null) return;
            _driverBody = _game.vehicle.GetComponent<Rigidbody>();
            _patrols[0] = CreateUnit(0);
        }

        private Patrol CreateUnit(int index)
        {
            var car = new CompetitionCar(_interceptor, "Patrol " + (index + 1), new Color(.045f, .084f, .135f));
            car.Root.gameObject.SetActive(false);
            return new Patrol { Car = car };
        }

        private void Dispatch(int index, Transform player)
        {
            var patrol = _patrols[index] ??= CreateUnit(index);
            CityRoadNetwork.NearestRoadPose(player.position, player.forward, out var pose, out var rotation);
            var direction = rotation * Vector3.forward;
            var offset = index == 0 ? -33f : index == 1 ? 56f : -64f;
            if (!CityRoadNetwork.InsideWorld(pose + direction * offset, 12f)) offset = -offset;
            patrol.Center = RoadCenter(pose + direction * offset);
            patrol.Speed = 12f;
            patrol.Heading = Quaternion.LookRotation(offset > 0f ? -direction : direction);
            patrol.Offset = Lane(patrol.Heading, index);
            patrol.YieldUntil = patrol.SkidAngle = 0f;
            patrol.Car.Root.gameObject.SetActive(true);
            patrol.Car.Move(patrol.Center + patrol.Offset, patrol.Heading, 0f, 0f);
        }

        private void Pursue()
        {
            if (_interceptor == null) return;
            var player = _game.vehicle.transform;
            if (_previousHits < _game.scoring.Hits)
            {
                _chaseHits += _game.scoring.Hits - _previousHits;
                _previousHits = _game.scoring.Hits;
                WantedLevel = Mathf.Min(5, 1 + (_chaseHits - 1) / 2);
                PeakWanted = Mathf.Max(PeakWanted, WantedLevel);
                while (_active < 1 + (WantedLevel - 1) / 2) Dispatch(_active++, player);
                _unseen = 0f;
                _statusAt = 0f;
            }
            if (WantedLevel == 0)
            {
                if (Time.time >= _noticeUntil) Status = "";
                return;
            }

            // Simulation time preserves reaction windows during impact slow motion.
            var dt = Time.deltaTime;
            var target = RoadCenter(player.position);
            var nearest = float.MaxValue;
            for (var i = 0; i < _active; i++)
            {
                var unit = _patrols[i];
                Follow(unit, i, target, dt);
                var separation = Vector3.Distance(player.position, unit.Car.Root.position);
                nearest = Mathf.Min(nearest, separation);
            }

            var offRoad = Vector3.Distance(target, player.position) > 12f;
            _unseen = nearest > 65f || offRoad ? _unseen + dt : 0f;
            var trapped = nearest < 8f && _game.vehicle.SpeedKmh < 13f && !offRoad;
            _pinned = trapped ? _pinned + dt : 0f;
            if (_pinned >= PinSeconds || _unseen >= EscapeSeconds)
            {
                EndPursuit(_pinned >= PinSeconds);
                return;
            }
            if (Time.time < _statusAt) return;
            _statusAt = Time.time + .2f;
            var detail = trapped ? $"Drive! Bust in {Mathf.CeilToInt(PinSeconds - _pinned)}s"
                : _unseen > 0f ? $"Escape in {Mathf.CeilToInt(EscapeSeconds - _unseen)}s"
                : $"Patrol {Mathf.RoundToInt(nearest)} m";
            Status = $"Wanted {WantedLevel}/5   •   {detail}";
        }

        private void Follow(Patrol unit, int index, Vector3 target, float dt)
        {
            var next = NextJunction(unit.Center, target);
            var toCorner = next - unit.Center;
            var remaining = toCorner.magnitude;
            var previous = unit.Center;
            var rotation = unit.Heading;
            var speed = 0f;
            if (remaining > .001f)
            {
                var desired = Quaternion.LookRotation(toCorner);
                // Wait for the passing car's tail to clear before starting the U-turn.
                if (Time.time >= unit.YieldUntil || Quaternion.Angle(rotation, desired) < 60f)
                    rotation = Quaternion.RotateTowards(rotation, desired, 260f * dt);
                // Leave room behind the player and stagger the supporting units.
                var lastLeg = next == target;
                var gap = lastLeg ? 4.8f + 3f * index : 0f;
                var cornerSpeed = lastLeg ? 0f : 9f;
                var limit = Mathf.Sqrt(cornerSpeed * cornerSpeed + 32f * Mathf.Max(0f, remaining - gap));
                speed = Mathf.Min(21f + 3.8f * WantedLevel, limit);
                if (Quaternion.Angle(rotation, desired) > 55f) speed = 0f;
                unit.Speed = Mathf.MoveTowards(unit.Speed, speed, (speed < unit.Speed ? 18f : 8f) * dt);
                var travel = Mathf.Min(unit.Speed * dt, Mathf.Max(0f, remaining - gap));
                unit.Center = Vector3.MoveTowards(unit.Center, next, travel);
                if (travel <= 0f) unit.Speed = 0f;
            }
            else unit.Speed = 0f;
            unit.Heading = rotation;
            if (dt > 0f && Time.time >= unit.YieldUntil)
                AnticipateRam(unit, (unit.Center - previous) / dt);

            // Keep the escape side fixed in world space while turning to pursue.
            // Rotating a lane offset through 180 degrees would sweep across the driver.
            var yielding = Time.time < unit.YieldUntil;
            var goal = yielding ? unit.YieldOffset : Lane(rotation, index);
            var shift = Vector3.Dot(goal - unit.Offset, rotation * Vector3.right);
            var yaw = yielding ? Mathf.Clamp(shift * 12f, -21f, 21f) : 0f;
            unit.SkidAngle = Mathf.MoveTowards(unit.SkidAngle, yaw, dt * 125f);
            unit.Offset = Vector3.MoveTowards(unit.Offset, goal, dt * (yielding ? 10f : 4f));
            unit.Car.Move(unit.Center + unit.Offset, rotation * Quaternion.Euler(0f, unit.SkidAngle, 0f), unit.Speed, dt);
        }

        private static Vector3 Lane(Quaternion heading, int index) =>
            heading * Vector3.right * (index == 0 ? .7f : index == 1 ? -2.5f : 3.5f);

        private void AnticipateRam(Patrol unit, Vector3 patrolVelocity)
        {
            var driver = _driverBody.linearVelocity;
            driver.y = 0f;
            // A slow or stationary driver can still be pinned by a patrol.
            if (driver.sqrMagnitude < 1f || _driverBody.position.y > _interceptor.size.y) return;
            var relative = driver - patrolVelocity;
            var speed = relative.magnitude;
            if (speed < 1f) return;
            var along = relative / speed;
            var delta = unit.Car.Root.position - _driverBody.position;
            var gap = Vector3.Dot(delta, along);
            var size = _game.Garage.Current.size;
            var length = (size.z + _interceptor.size.z) * .5f;
            if (gap <= 0f || gap > length + speed * .62f) return;

            var side = Vector3.Cross(Vector3.up, along);
            var separation = Vector3.Dot(delta, side);
            var clearance = .55f + HalfSpan(size, _driverBody.rotation, side)
                + HalfSpan(_interceptor.size, unit.Heading, side);
            if (Mathf.Abs(separation) >= clearance) return;

            // Choose the nearer shoulder unless that side runs out of pavement.
            // Even a diagonally aligned interceptor stays inside the narrowest street.
            var limit = CityRoadNetwork.CrossStreetHalfWidth - _interceptor.size.magnitude * .5f;
            var sign = Mathf.Sign(separation);
            var shift = sign * clearance - separation;
            var aim = unit.Offset + side * shift;
            if (aim.sqrMagnitude > limit * limit)
            {
                var other = aim - side * (sign * 2f * clearance);
                if (other.sqrMagnitude < aim.sqrMagnitude) aim = other;
            }
            unit.YieldOffset = Vector3.ClampMagnitude(aim, limit);
            unit.YieldUntil = Time.time + Mathf.Clamp((gap + length) / speed + .25f, .8f, 2f);
        }

        private static float HalfSpan(Vector3 size, Quaternion heading, Vector3 axis) =>
            .5f * (size.x * Mathf.Abs(Vector3.Dot(heading * Vector3.right, axis)) +
                   size.z * Mathf.Abs(Vector3.Dot(heading * Vector3.forward, axis)));

        private void EndPursuit(bool caught)
        {
            for (var i = 0; i < _active; i++) _patrols[i].Car.Root.gameObject.SetActive(false);
            _chaseHits = _active = WantedLevel = 0;
            _pinned = _unseen = 0f;
            _noticeUntil = Time.time + 4f;
            if (!caught)
            {
                Escapes++;
                Status = "Escaped   •   All clear";
                return;
            }

            Busts++;
            // Apply the fine to this run's credits and keep the player in place.
            Status = "Busted   /   25 CR fine on this drive";
        }

        internal static Vector3 RoadCenter(Vector3 point)
        {
            var avenue = CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, point.x);
            var crossing = CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, point.z);
            return Mathf.Abs(avenue - point.x) <= Mathf.Abs(crossing - point.z)
                ? new Vector3(avenue, Ground, point.z) : new Vector3(point.x, Ground, crossing);
        }

        // Both endpoints lie on the city grid. Two perpendicular roads share
        // one junction. Parallel roads need the cheapest connecting cross street.
        internal static Vector3 NextJunction(Vector3 from, Vector3 target)
        {
            var x = CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, from.x);
            var z = CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, from.z);
            var avenue = Mathf.Abs(from.x - x) < .001f;
            var street = Mathf.Abs(from.z - z) < .001f;
            if (avenue && target.x == x || street && target.z == z) return target;
            if (street && CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, target.x) == target.x)
                return new Vector3(target.x, Ground, z);
            if (avenue && CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, target.z) == target.z)
                return new Vector3(x, Ground, target.z);
            return avenue
                ? new Vector3(x, Ground, Connector(CityRoadNetwork.CrossStreetZ, from.z, target.z))
                : new Vector3(Connector(CityRoadNetwork.AvenueX, from.x, target.x), Ground, z);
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
