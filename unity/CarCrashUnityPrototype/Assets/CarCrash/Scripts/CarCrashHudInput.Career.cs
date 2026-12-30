using UnityEngine;

namespace CarCrash
{
    // Sample the physics body, not the interpolated camera or the magnitude on the speedometer.
    // A downhill drop, spin, recovery teleport or shove at the start is not a driven distance.
    public sealed class RoadProgress
    {
        public float Meters { get; private set; }
        public float PaceMeters { get; private set; }
        public float PeakKmh { get; private set; }
        public bool AtPace { get; private set; }
        private Vector3 _lastPosition;
        private bool _tracking;
        private float _coast;

        public void Interrupt()
        {
            _tracking = AtPace = false;
            _coast = 0f;
        }

        public void Sample(Vector3 position, Vector3 forward, Vector3 velocity, bool grounded, float throttle,
            bool braking, float seconds, int paceKmh)
        {
            // Let the driver briefly lift for a corner. A parked car cannot earn progress from traffic.
            _coast = throttle > .1f ? .75f : _coast - seconds;
            if (!grounded || braking || throttle < 0f || _coast <= 0f || seconds <= 0f)
            {
                Interrupt();
                return;
            }

            forward.y = 0f;
            forward.Normalize();
            float travel = Vector3.Dot(position - _lastPosition, forward);
            _lastPosition = position;
            AtPace = false;
            if (!_tracking)
            {
                _tracking = true;
                return;
            }
            // Require both actual displacement and matching forward velocity. Reject discontinuities
            // including the first step after an automatic reset or a change of spawn.
            if (travel <= 0f || travel > 110f * seconds) return;
            float speed = Mathf.Min(travel / seconds, Vector3.Dot(velocity, forward));
            if (speed < 1f) return;
            float meters = speed * seconds;
            Meters += meters;
            float kmh = speed * 3.6f;
            if (Meters >= 1f) PeakKmh = Mathf.Max(PeakKmh, kmh);
            AtPace = paceKmh > 0 && kmh >= paceKmh;
            if (AtPace) PaceMeters += meters;
        }
    }

    public sealed partial class CarCrashHudInput
    {
        public CoastalDrive Coast { get; private set; }
        private RoadProgress _road = new();
        private Rigidbody _driveBody;
        public float DriveMeters => _road.Meters;
        public bool HasDriven => DriveMeters >= 1f;
        public float PaceMeters => _road.PaceMeters;
        public bool AtPace => _road.AtPace;
        public float PeakSpeed => _road.PeakKmh;
        public int CareerIndex { get; private set; } = -1;
        public bool InCareer => CareerIndex >= 0;
        public bool VisitMission => InCareer && Goal.Goal == CoastGoal.Visit;
        public CoastEvent Goal => CoastCareer.Event(CareerIndex);
        public bool GoalAchieved { get; private set; }
        public int DriveCoins { get; private set; }
        public int DailyCoins { get; private set; }
        private bool _banked;
        private static int _retryCareer = -1;
        private static int _retryDailySlot = -1;
        private static int _returnCareer = -1;
        // Transfer a restart request once, across the scene load into the garage.
        private static (int career, int daily, bool demo)? _nextGarageRun;
        private (int career, int daily, bool demo)? _garageRun;
        public bool GarageRestart => _garageRun.HasValue;
        public bool CareerSprint => InCareer && Goal.Goal == CoastGoal.Sprint;
        public float RunLimit => CareerSprint ? Goal.Target : IsMission ? SelectedCourse.TimeLimit : 0f;
        private int _runDay;
        private int _dailySlot = -1;
        public bool TrackingDaily => _dailySlot > 0;
        public CoastEvent TrackedGoal => CoastDaily.Task(_runDay, _dailySlot);
        public bool DailyExpired => _runDay != CoastDaily.Today;
        public bool DailyPaid { get; private set; }

        public void StartDailyChallenge(int slot)
        {
            if (Phase != RunPhase.Home || slot < 1 || slot > 2) return;
            Hud.CloseHub();
            _dailySlot = slot;
            StartFreeDrive();
        }

        public void StartCareer(int index)
        {
            if (Phase != RunPhase.Home || !CoastCareer.Available(index)) return;
            Hud.CloseHub();
            CareerIndex = index;
            _dailyTrialDay = null;
            Mode = Goal.Trial ? DriveMode.TimeTrial : Goal.Course ? DriveMode.ImpactRun : DriveMode.FreeDrive;
            if (Goal.Course) Phase = RunPhase.Briefing;
            BeginRun();
        }

        private void BeginProgress()
        {
            _runDay = CoastDaily.Today;
            _road = new RoadProgress();
            _driveBody = vehicle.GetComponent<Rigidbody>();
            scoring.WaitingForDriver = !IsMission && (InCareer || TrackingDaily);
            if (VisitMission && Goal.Index == 4) Navigation.PositionForMarketMorning(vehicle);
            Competition.Begin(this);
            if (VisitMission) Navigation.NavigateTo(Goal.Route);
            if (TrackingDaily) DailyPaid = CoastDaily.Progress(_runDay, _dailySlot) >= TrackedGoal.Target;
        }

        private void FixedUpdate()
        {
            if (Phase != RunPhase.Driving) return;
            _road.Sample(_driveBody.position, _driveBody.rotation * Vector3.forward, _driveBody.linearVelocity,
                vehicle.OnRoad, vehicle.RequestedThrottle, vehicle.CurrentBrake > .1f, Time.fixedDeltaTime,
                InCareer ? Goal.PaceKmh : 0);
            if (HasDriven) scoring.WaitingForDriver = false;
            Competition.StepPatrolPhysics();
        }

        private void StepProgress()
        {
            Competition.Step();
            if (InCareer && !IsMission && Goal.Passed(this)) FinishRun();
        }

        private void BankRewards()
        {
            if (_banked || DrivingDemoActive || Phase is not (RunPhase.Paused or RunPhase.Driving or RunPhase.Results)) return;
            _banked = true;
            var completed = IsMission && Mission.Completed;
            int baseCoins = IsMission
                ? completed ? 100 + (IsTrial ? Competition.Position == 1 ? 75 : 0 : Mission.Score / 5) : 0
                : FreeDriveReward(scoring.Hits, scoring.Score, Coast.Tricks, DriveMeters,
                    Competition.Busts, Competition.EscapeCredits);
            GoalAchieved = InCareer && Goal.Passed(this);
            int bonus = GoalAchieved ? CoastCareer.Complete(CareerIndex) : 0;
            int day = CoastDaily.Today;
            if (day == _runDay)
            {
                if (DailyTrial && completed && _dailyTrialDay == TimeTrialCareer.DayKey(System.DateTime.UtcNow))
                    DailyCoins = CoastDaily.Record(day, 0, 1);
                if (!IsMission && HasDriven)
                    for (int i = 1; i < 3; i++)
                        DailyCoins += CoastDaily.Record(day, i, CoastDaily.Task(day, i).Progress(this));
            }
            DriveCoins = baseCoins + bonus + DailyCoins;
            CoastWallet.Credit(DriveCoins);
            if (DriveCoins == 0 && !Application.isBatchMode) PlayerPrefs.Save();
        }
        // An escape is paid in full even after the base drive reaches its cap.
        public static int FreeDriveReward(int hits, int score, int tricks, float metres, int busts, int escapes) =>
            Mathf.Clamp(hits * 8 + score / 100 + tricks * 50 + (int)(metres / 40) - busts * 25, 0, 1000) + escapes;

        internal static string Credits(int amount) => amount == 1 ? "1 credit" : $"{amount:N0} credits";
        public string Earnings => "+" + Credits(DriveCoins) + (DailyCoins > 0 ? $" ({DailyCoins} daily bonus included)" : "");

        private void ResumeProgress()
        {
            if (_retryImmediately && _retryDailySlot > 0 && !IsMission)
                _dailySlot = _retryDailySlot;
            _retryDailySlot = -1;
            if (_returnCareer >= 0 && Phase == RunPhase.Home) Hud.OpenCareerAt(_returnCareer);
            _returnCareer = -1;
            if (_retryCareer >= 0)
            {
                var id = _retryCareer;
                _retryCareer = -1;
                StartCareer(id);
            }
        }
    }
}
