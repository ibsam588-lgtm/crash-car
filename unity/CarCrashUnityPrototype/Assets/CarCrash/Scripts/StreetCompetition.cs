using System;
using UnityEngine;

namespace CarCrash
{
    public sealed partial class CarCrashHudInput
    {
        public StreetCompetition Competition { get; } = new();

        private void FixedUpdate()
        {
            if (Phase == RunPhase.Driving) Competition.StepPatrolPhysics();
        }
    }

    public sealed partial class StreetCompetition
    {
        private sealed class Rival
        {
            public CompetitionCar Car;
            public string Name;
            public float Meters, Lane, Cruise, Acceleration, TurnSpeed, Speed, FinishTime;
        }

        private CarCrashHudInput _game;
        private StreetRaceLine _line;
        private readonly Rival[] _rivals = new Rival[3];
        private float _raceTime, _statusAt;

        public int Position { get; private set; }
        public int FieldSize => _line == null ? 0 : 1 + _rivals.Length;
        public string Status { get; private set; } = "";
        public string FinishOrder { get; private set; } = "";
        public float RivalDistance(int index) => _line == null || index < 0 || index >= _rivals.Length
            ? 0f : Mathf.Min(_line.Length, _rivals[index].Meters);

        // Read the same transforms used by the race, including a ghosted close pass.
        public bool TryGetRival(int index, out Transform car, out bool leader)
        {
            car = null;
            leader = false;
            if (_line == null || (uint)index >= _rivals.Length) return false;
            var rival = _rivals[index];
            if (rival == null || rival.FinishTime > 0f || !rival.Car.Root.gameObject.activeInHierarchy) return false;
            car = rival.Car.Root;
            leader = Position > 1;
            for (int i = 0; leader && i < _rivals.Length; i++)
                if (_rivals[i].Meters > rival.Meters || (i < index && _rivals[i].Meters == rival.Meters))
                    leader = false;
            return true;
        }

        public void Begin(CarCrashHudInput game)
        {
            if (_game != null || game.DrivingDemoActive || game.IsDuel || game.DailyTrial || game.Garage == null) return;
            _game = game;
            if (!game.IsMission)
            {
                PreparePatrol();
                return;
            }
            if (!game.IsTrial) return;
            var course = game.SelectedCourse;
            _line = new StreetRaceLine(course);
            var pace = _line.Length / course.Gold;
            // Trade straight-line speed for launch and corner speed. Long straights
            // favour Jax, sweeping bends favour Rio and tight chicanes favour Kit.
            _rivals[0] = Grid("Jax", "apex", new Color(.85f, .16f, .055f), -2.85f, 3f, pace * 1.15f, 5.4f, 8f);
            _rivals[1] = Grid("Rio", "roadbreaker", new Color(.02f, .44f, .64f), 2.4f, -2f, pace * 1.05f, 6.5f, 10.5f);
            _rivals[2] = Grid("Kit", "suv", new Color(.97f, .62f, .08f), -5.3f, -5f, pace * 1.005f, 7.7f, 12.4f);
            Position = 2;
            Status = "P2 / 4   •   Street race";
        }

        private Rival Grid(string name, string id, Color paint, float lane, float start, float cruise, float acceleration, float turnSpeed)
        {
            var spec = Array.Find(_game.Garage.vehicles, item => item.id == id);
            var car = new CompetitionCar(spec, "Rival " + name, paint, _game.vehicle.transform);
            _line.Sample(start, lane, out var position, out var rotation);
            car.Move(position, rotation, 0f, 0f);
            return new Rival { Car = car, Name = name, Lane = lane, Meters = start, Cruise = cruise,
                Acceleration = acceleration, TurnSpeed = turnSpeed };
        }

        public void Step()
        {
            if (_game == null || Time.timeScale <= 0f) return;
            if (_line != null) Race();
            else if (!_game.IsMission) Pursue();
        }

        private void Race()
        {
            var mission = _game.Mission;
            if (mission.TimedOut || FinishOrder.Length > 0) return;
            var progress = mission.Completed ? _line.Length
                : _line.Progress(mission.VehicleBody.position, mission.PassedCheckpoints);
            // Recovering adds four seconds to the clock. Advance rivals through that
            // penalty too, in small steps to preserve braking and corner speeds.
            while (_raceTime < _game.ElapsedSeconds)
            {
                var dt = Mathf.Min(.05f, _game.ElapsedSeconds - _raceTime);
                _raceTime += dt;
                foreach (var rival in _rivals)
                {
                    if (rival.Meters >= _line.Length + 8f) continue;
                    var target = _line.SpeedLimit(rival.Meters, rival.Cruise, rival.TurnSpeed);
                    rival.Speed = Mathf.MoveTowards(rival.Speed, target, (target < rival.Speed ? 11f : rival.Acceleration) * dt);
                    rival.Meters += rival.Speed * dt;
                    if (rival.Meters >= _line.Length && rival.FinishTime == 0f)
                        rival.FinishTime = _raceTime - (rival.Meters - _line.Length) / rival.Speed;
                }
            }

            var previous = Position;
            Position = 1;
            Rival ahead = null;
            foreach (var rival in _rivals)
            {
                if (rival.Meters > progress)
                {
                    Position++;
                    if (ahead == null || rival.Meters < ahead.Meters) ahead = rival;
                }
                if (rival.Meters >= _line.Length + 8f)
                {
                    if (rival.Car.Root.gameObject.activeSelf) rival.Car.Root.gameObject.SetActive(false);
                    continue;
                }
                _line.Sample(rival.Meters, rival.Lane, out var position, out var rotation);
                rival.Car.Move(position, rotation, rival.Speed, Time.deltaTime);
            }

            if (mission.Completed)
            {
                // Cars still racing when the player finishes are ordered by distance.
                var order = (Rival[])_rivals.Clone();
                Array.Sort(order, (a, b) => a.FinishTime > 0f && b.FinishTime > 0f
                    ? a.FinishTime.CompareTo(b.FinishTime) : b.Meters.CompareTo(a.Meters));
                var names = new string[FieldSize];
                var next = 0;
                for (var i = 0; i < names.Length; i++)
                    names[i] = (i + 1) + " " + (i + 1 == Position ? "You" : order[next++].Name);
                FinishOrder = string.Join("  •  ", names);
            }
            if (_statusAt > _raceTime && previous == Position && !mission.Completed) return;
            _statusAt = _raceTime + .2f;
            var gap = ahead == null ? "Leading" : ahead.FinishTime > 0 ? ahead.Name + " finished"
                : $"{ahead.Name} +{Mathf.CeilToInt(ahead.Meters - progress)} m";
            Status = $"P{Position} / {FieldSize}   •   {gap}";
        }
    }
}
