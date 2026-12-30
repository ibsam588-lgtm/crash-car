using UnityEngine;

namespace CarCrash
{
    public sealed partial class StreetCompetition
    {
        private const float PickupDelay = 3f;
        private const float PickupInterval = 14f;
        private const float PickupLifetime = 9f;
        private const float PickupRadius = 1.65f;
        private PursuitStar _pickup;
        private Vector3 _previousPosition;
        private float _nextPickup, _pickupExpiry, _pickupNotice;
        private int _pickupLane = 1;

        public int StarsCollected { get; private set; }

        public bool TryGetStarPickup(out Vector3 position)
        {
            if (_pickup != null && _pickup.Available)
            {
                position = _pickup.transform.position;
                return true;
            }
            position = default;
            return false;
        }

        private void StepPickup(bool inSight)
        {
            var position = _driverBody.position;
            var from = _previousPosition;
            _previousPosition = position;

            if (TryGetStarPickup(out var star))
            {
                if (Time.time >= _pickupExpiry)
                {
                    _pickup.Hide();
                    _statusAt = 0f;
                }
                else if (CrossedPickup(from, position, star))
                {
                    _pickup.Collect();
                    _game.vehicle.GetComponent<VehicleAudio>()?.PlayStarPickup();
                    StarsCollected++;
                    if (WantedLevel == 1)
                    {
                        EndPursuit(false);
                        return;
                    }

                    ClearAttacks();
                    _noRamUntil = Time.time + 1.5f;
                    WantedLevel--;
                    RecallAbove(WantedLevel);
                    // Preserve time already spent hidden. Don't let the next
                    // natural star drop count the pickup a second time.
                    if (_unseen > 0f) _starsAtCover--;
                    _visibleSeconds = _pinned = _statusAt = 0f;
                    _pickupNotice = Time.time + 1.35f;
                }
                return;
            }

            if (!inSight || Time.time < _nextPickup || _game.vehicle.StuntFlight ||
                _game.vehicle.ForwardSpeedKmh < 25f) return;
            _nextPickup = Time.time + .6f;
            if (!FindPickupLane(position, out var spot)) return;
            if (_pickup == null) _pickup = PursuitStar.Create(_game);
            if (_pickup == null) return;
            _pickup.Show(spot, PickupLifetime);
            _pickupLane = -_pickupLane;
            _pickupExpiry = Time.time + PickupLifetime;
            _nextPickup = Time.time + PickupInterval;
            _statusAt = 0f;
        }

        private bool CrossedPickup(Vector3 from, Vector3 to, Vector3 spot)
        {
            // Test the swept path even when a fast car skips across the ring
            // between rendered frames. Recovery jumps must never earn a pickup.
            var step = to - from;
            var distanceSq = step.sqrMagnitude;
            var maxTravel = (_driverBody.linearVelocity.magnitude + 10f) * (Time.deltaTime + Time.fixedDeltaTime) + .5f;
            if (distanceSq < .000001f || distanceSq > maxTravel * maxTravel || _game.vehicle.StuntFlight ||
                _driverBody.linearVelocity.sqrMagnitude < .25f) return false;
            var t = Mathf.Clamp01(Vector3.Dot(spot - from, step) / distanceSq);
            var delta = from + step * t - spot;
            return Mathf.Abs(delta.y) < 1.2f && delta.x * delta.x + delta.z * delta.z <= PickupRadius * PickupRadius;
        }

        private bool FindPickupLane(Vector3 position, out Vector3 spot)
        {
            spot = default;
            var forward = _driverBody.rotation * Vector3.forward;
            var center = PursuitRoad(position, forward, out var avenue);
            var axis = avenue ? Vector3.forward * Mathf.Sign(forward.z) : Vector3.right * Mathf.Sign(forward.x);
            var side = Vector3.Cross(Vector3.up, axis);
            var shoulder = RoadShoulder(side);
            var lane = Vector3.Dot(position - center, side);
            if (Mathf.Abs(lane) > shoulder || Vector3.Dot(forward, axis) < .94f) return false;
            var ahead = Mathf.Clamp(_game.vehicle.ForwardSpeedKmh / 3.6f * 2.8f, 34f, 86f);
            for (int i = 0; i < 8; i++)
            {
                var direction = i % 2 == 0 ? _pickupLane : -_pickupLane;
                var offset = lane + 3.6f * direction;
                if (Mathf.Abs(offset) > shoulder) continue;
                var point = center + axis * (ahead + (i / 2) * 4f) + side * offset;
                if (!CityRoadNetwork.InsideWorld(point, 12f)) continue;
                if (avenue && center.x == CityRoadNetwork.CoastX &&
                    (point.z < CityRoadNetwork.CoastStart || point.z > CityRoadNetwork.CoastEnd)) continue;
                // Leave the intersections, stunt ramps and occupied lanes clear.
                var cross = avenue ? point.z : point.x;
                var roads = avenue ? CityRoadNetwork.CrossStreetZ : CityRoadNetwork.NavigationRoadX;
                if (Mathf.Abs(CityRoadNetwork.Nearest(roads, cross) - cross) < 8f) continue;
                if (Physics.CheckBox(point + Vector3.up, new Vector3(1.55f, .8f, 3.4f),
                    Quaternion.LookRotation(axis), ~0, QueryTriggerInteraction.Ignore)) continue;
                spot = point;
                return true;
            }
            return false;
        }

        private string PickupHint(Vector3 spot)
        {
            var delta = spot - _driverBody.position;
            var side = Vector3.Dot(delta, _driverBody.rotation * Vector3.right);
            var direction = Vector3.Dot(delta, _driverBody.rotation * Vector3.forward) < 0 ? "Back" :
                Mathf.Abs(side) < PickupRadius ? "Ahead" : side < 0 ? "Left" : "Right";
            return $"-1 star   •   {direction} {Mathf.RoundToInt(delta.magnitude)} m";
        }
    }
}
