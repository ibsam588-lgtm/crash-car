using UnityEngine;

namespace CarCrash
{
    public sealed partial class StreetCompetition
    {
        public const int GunnerLevel = 3;
        public const float ShotWarning = 1.5f;
        private const int BurstSize = 3;
        private const float ShotInterval = .17f;
        private Patrol _gunnerUnit;
        private PatrolGunner _passenger;
        private PatrolLaneWarning _laneWarning;
        private VehicleAudio _patrolAudio;
        private Vector3 _fireHeading, _fireOrigin;
        private float _fireSpeed, _windowSide, _aimStarted, _shotAt, _nextVolley, _noRamUntil;
        private float _heldLane, _flankRetreat, _noticeEnds, _braking;
        private int _round;
        private bool _volleyHit, _markedLane;
        private string _combatNotice;

        public bool GunThreat => _gunnerUnit != null;
        public float AimProgress => GunThreat ? Mathf.Clamp01((Time.time - _aimStarted) / ShotWarning) : 0f;
        public int PatrolShots { get; private set; }
        public int PatrolBurstsHit { get; private set; }

        // Patrol 3 takes a parallel lane and matches pace before the passenger
        // leans out. Keep the actual car on the road and subject to traffic.
        private bool TryFlank(Patrol unit, Vector3 target, float dt)
        {
            var body = unit.Mover.Body;
            PursuitRoad(_driverBody.position, _driverBody.rotation * Vector3.forward, out var avenue);
            var axis = avenue ? Vector3.forward : Vector3.right;
            var heading = axis * Mathf.Sign(Vector3.Dot(_driverBody.rotation * Vector3.forward, axis));
            var right = Vector3.Cross(Vector3.up, heading);
            var speed = Vector3.Dot(_driverBody.linearVelocity, heading);
            if (WantedLevel < GunnerLevel || _unseen > 0f || speed < 5.6f ||
                Vector3.Dot(unit.Heading * Vector3.forward, heading) < .95f ||
                Vector3.Dot(_driverBody.rotation * Vector3.forward, heading) < .94f ||
                Mathf.Abs(Vector3.Dot(unit.Center - target, right)) > .1f)
                return false;

            var gap = Vector3.Dot(body.position - _driverBody.position, heading);
            if (gap > 14f || gap < -80f) return false;
            var shoulder = RoadShoulder(right);
            var driverLane = Vector3.Dot(_driverBody.position - target, right);
            if (Mathf.Abs(driverLane) > shoulder + 1.35f) return false;
            var lane = Vector3.Dot(unit.Offset, right);
            var retreat = Time.time < _flankRetreat;
            var side = driverLane - 4f >= -shoulder ? 1f : -1f;
            // Once alongside, never cut across the driver's lane to change sides.
            if (gap > -9f) side = Mathf.Sign(driverLane - lane);
            var desiredLane = GunThreat || retreat ? _heldLane : Mathf.Clamp(driverLane - side * 4f, -shoulder, shoulder);
            var clear = Mathf.Abs(driverLane - lane) > 3f && Mathf.Abs(driverLane - desiredLane) > 3f;
            var lead = retreat ? -11f : clear ? 2.3f : -9f;
            var desiredSpeed = Mathf.Clamp(speed + (lead - gap) * .94f, 0, 34f + 2.8f * WantedLevel);
            unit.Speed = Mathf.MoveTowards(unit.Speed, desiredSpeed, (unit.Speed > desiredSpeed ? 16f : 9f) * dt);
            float change = Mathf.Clamp((desiredLane - lane) * 2.5f, -3.8f, 3.8f) * dt;
            var offset = right * (lane + change);
            var center = unit.Center + heading * (unit.Speed * dt);
            var step = center + offset - body.position;
            var steering = Quaternion.LookRotation(heading + right * (change / (dt * Mathf.Max(15f, unit.Speed))));
            var rotation = Quaternion.RotateTowards(unit.Heading, steering, 55f * dt);
            if (!CityRoadNetwork.InsideWorld(center + offset, 5f)) return false;
            if (step.sqrMagnitude > .000001f && PathBlocked(unit, rotation, step))
            {
                unit.Speed = 0;
                unit.Mover.DrivePatrol(body.position, unit.Heading);
                return true;
            }
            unit.Heading = rotation;
            unit.Offset = offset;
            unit.Center = center;
            unit.Mover.DrivePatrol(center + offset, rotation);
            if (!retreat && !GunThreat && !RamThreat && clear && gap > -.8f && gap < 4.5f &&
                Mathf.Abs(driverLane - lane) < 6f && Mathf.Abs(speed - unit.Speed) < 4.5f &&
                Mathf.Abs(lane - desiredLane) < .7f && Time.time >= _nextVolley &&
                Time.time >= _pickupNotice && !_game.vehicle.StuntFlight && unit.HasSight &&
                speed > 7f && _game.vehicle.CurrentBrake < .1f)
                StartVolley(unit, heading, side, lane, speed);
            return true;
        }

        // The arcade controller lowers the physics center of mass below the
        // chassis. Use the actual vehicle hull so the ray meets its bodywork.
        private Vector3 CarTarget => _driverBody.position + _driverBody.rotation * _game.Garage.Current.colliderCenter;

        private void StartVolley(Patrol unit, Vector3 heading, float side, float lane, float speed)
        {
            var window = unit.Car.Root.TransformPoint(new Vector3(side * 1.05f, 1.1f, .1f));
            if (!ClearShot(unit, window, out _)) return;
            _gunnerUnit = unit;
            _passenger ??= unit.Car.Root.gameObject.AddComponent<PatrolGunner>();
            _fireOrigin = CarTarget;
            _fireHeading = heading;
            _fireSpeed = speed;
            _windowSide = side;
            _heldLane = lane;
            _aimStarted = Time.time;
            _shotAt = Time.time + ShotWarning;
            _volleyHit = false;
            _round = 0;
            _braking = 0f;
            _statusAt = 0f;
            _patrolAudio?.PlayPoliceWarning();
        }

        // Patrol visibility is deliberately forgiving. Gunfire needs a clear
        // ray all the way to the player's hull, including traffic and street props.
        private bool ClearShot(Patrol unit, Vector3 from, out Vector3 impact)
        {
            var delta = CarTarget - from;
            var count = Physics.RaycastNonAlloc(from, delta.normalized, _pathHits, delta.magnitude, ~0, QueryTriggerInteraction.Ignore);
            impact = CarTarget;
            float distance = float.MaxValue;
            bool found = false;
            for (int i = 0; i < count; ++i)
            {
                var hit = _pathHits[i];
                if (hit.rigidbody == unit.Mover.Body || hit.distance >= distance) continue;
                distance = hit.distance;
                found = hit.rigidbody == _driverBody;
                impact = hit.point;
            }
            return found && count < _pathHits.Length;
        }

        private void UpdateAttacks()
        {
            if (RamThreat)
            {
                if (_laneWarning == null)
                    _laneWarning = new GameObject("Patrol charge lane").AddComponent<PatrolLaneWarning>();
                if (!_markedLane) _patrolAudio?.PlayPoliceWarning();
                _laneWarning.Show(RamLanePoint, _attackHeading, RamProgress, _attacker.Mover.PatrolRamming);
            }
            else if (_markedLane) _laneWarning.Hide();
            _markedLane = RamThreat;
            if (!GunThreat) return;

            var unit = _gunnerUnit;
            var toPlayer = CarTarget - unit.Mover.Body.position;
            var moved = CarTarget - _fireOrigin;
            var right = Vector3.Cross(Vector3.up, _fireHeading);
            _braking = _game.vehicle.CurrentBrake > .5f ? _braking + Time.deltaTime : 0f;
            // Hold the original lane and pace. A lane change, quick turn or
            // hard brake beats the burst, even while the cruiser can see us.
            if (WantedLevel < GunnerLevel || unit.Mover.IsReleased || !unit.Mover.isActiveAndEnabled ||
                !unit.HasSight || _unseen > 0f || _pinned > 0f || _game.vehicle.StuntFlight || _braking >= .18f ||
                _game.vehicle.ForwardSpeedKmh < 16f || Vector3.Dot(right, toPlayer) * _windowSide < 2.2f ||
                Vector3.Dot(_driverBody.rotation * Vector3.forward, _fireHeading) < .93f ||
                Mathf.Abs(Vector3.Dot(right, moved)) > 1.65f ||
                Mathf.Abs(Vector3.Dot(moved, _fireHeading) - _fireSpeed * (Time.time - _aimStarted)) > 5f ||
                toPlayer.sqrMagnitude > 11f * 11f)
            {
                StopVolley(true);
                return;
            }
            _passenger.Aim(CarTarget, _windowSide);
            var from = _passenger.Muzzle;
            if (!ClearShot(unit, from, out var impact))
            {
                StopVolley(true);
                return;
            }
            if (Time.time < _shotAt) return;

            _passenger.Fire(impact, true);
            _patrolAudio?.PlayPatrolShot();
            PatrolShots++;
            if (!_volleyHit)
            {
                _game.scoring.RegisterPatrolShot(impact);
                PatrolBurstsHit++;
                _volleyHit = true;
            }
            if (++_round >= BurstSize) StopVolley(true);
            else _shotAt = Time.time + ShotInterval;
        }

        private void StopVolley(bool feedback)
        {
            if (!GunThreat) return;
            _passenger.Stow();
            _gunnerUnit = null;
            _nextVolley = Time.time + Mathf.Lerp(8f, 6f, (WantedLevel - GunnerLevel) * .5f);
            _noRamUntil = Time.time + 2f;
            _flankRetreat = Time.time + 3f;
            _statusAt = 0f;
            if (!feedback) return;
            _noticeEnds = Time.time + 1.2f;
            _combatNotice = _volleyHit ? "Body hit   •   Keep moving" : "Burst evaded";
        }

        private void ClearAttacks()
        {
            if (_attacker != null) CancelRam();
            if (_markedLane) _laneWarning.Hide();
            _markedLane = false;
            StopVolley(false);
            _noticeEnds = 0f;
        }
    }
}
