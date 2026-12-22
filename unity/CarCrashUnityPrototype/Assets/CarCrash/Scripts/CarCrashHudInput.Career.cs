using UnityEngine;

namespace CarCrash
{
    public sealed partial class CarCrashHudInput
    {
        public CoastalDrive Coast { get; private set; }
        public float DriveMeters { get; private set; }
        public int CareerIndex { get; private set; } = -1;
        public bool InCareer => CareerIndex >= 0;
        public CoastEvent Goal => CoastCareer.Event(CareerIndex);
        public bool GoalAchieved { get; private set; }
        public int DriveCoins { get; private set; }
        public int DailyCoins { get; private set; }
        private bool _banked;
        private static int _retryCareer = -1;
        private static bool _returnCareer;
        private int _runDay;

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
            Competition.Begin(this);
            if (InCareer && Goal.Goal == CoastGoal.Visit) Navigation.NavigateTo(Goal.Route);
        }

        private void StepProgress()
        {
            DriveMeters += Mathf.Min(vehicle.SpeedKmh, 400f) * Time.deltaTime / 3.6f;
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
                : Mathf.Clamp(scoring.Hits * 8 + scoring.Score / 100 + Coast.Tricks * 50 + Competition.Escapes * 80 +
                    (int)(DriveMeters / 40) - Competition.Busts * 25, 0, 1000);
            GoalAchieved = InCareer && Goal.Passed(this);
            int bonus = GoalAchieved ? CoastCareer.Complete(CareerIndex) : 0;
            int day = CoastDaily.Today;
            if (day == _runDay)
            {
                if (DailyTrial && completed && _dailyTrialDay == TimeTrialCareer.DayKey(System.DateTime.UtcNow))
                    DailyCoins = CoastDaily.Record(day, 0, 1);
                if (!IsMission)
                    for (int i = 1; i < 3; i++)
                        DailyCoins += CoastDaily.Record(day, i, CoastDaily.Task(day, i).Progress(this));
            }
            DriveCoins = baseCoins + bonus + DailyCoins;
            CoastWallet.Credit(DriveCoins);
            if (DriveCoins == 0 && !Application.isBatchMode) PlayerPrefs.Save();
        }
        public string Earnings => $"+{DriveCoins:N0} CR" + (DailyCoins > 0 ? $"  /  Daily +{DailyCoins} included" : "");

        private void ResumeProgress()
        {
            if (_returnCareer && Phase == RunPhase.Home)
            {
                _returnCareer = false;
                Hud.OpenCareer();
            }
            if (_retryCareer >= 0)
            {
                var id = _retryCareer;
                _retryCareer = -1;
                StartCareer(id);
            }
        }
    }
}
