using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private GameObject _careerReport;
        private RacingHudGraphic _wantedStars;
        private RectTransform _chaseClock;
        private Image _chaseFill;
        private Text _raceRank, _careerHeadline, _careerDetails, _careerPoints, _careerAdvice;
        private Text _careerCreditHint;

        private void BuildLiveProgress(Transform root, float center, float width, float top)
        {
            var panel = Shape(root, "Navigation hint background", center - width * .5f, top, width, 36,
                RacingHudGraphic.Shape.Panel, NightPanel);
            panel.cornerRadius = 13;
            _eventBacking = panel.gameObject;
            _eventLabel = FitLine(Label(panel.transform, "", 10, 3, width - 20, 28, 16, White, TextAnchor.MiddleCenter), 11);
            _raceRank = FitLine(Label(panel.transform, "", 10, 29, width - 20, 26, 15, Accent, TextAnchor.MiddleCenter), 11);
            var starWidth = Mathf.Min(width * .33f, 110f);
            _wantedStars = Shape(panel.transform, "Wanted stars", 10, 7, starWidth, 20,
                RacingHudGraphic.Shape.WantedStars, new Color32(255, 202, 72, 255));
            _wantedStars.gameObject.SetActive(false);
            var timerWidth = Mathf.Min(300f, width - 36f);
            _chaseClock = Meter(panel.transform, "Pursuit timer", (width - timerWidth) * .5f, 29, timerWidth, 3f, Accent);
            _chaseFill = _chaseClock.GetComponent<Image>();
            _chaseClock.parent.gameObject.SetActive(false);
            _eventBacking.SetActive(false);
        }

        private void RefreshLiveProgress(ImpactMission course, int hits)
        {
            if (!_race.activeSelf || _session.Phase != CarCrashHudInput.RunPhase.Driving)
            {
                _eventBacking.SetActive(false);
                return;
            }
            var race = _session.Competition;
            var status = _session.IsDuel ? _session.DuelStatus : race.Status;
            var wanted = race.WantedLevel > 0;
            var ranked = wanted || !string.IsNullOrEmpty(status);
            var hint = DrivingInstruction(course, hits, ranked);
            var hasHint = !string.IsNullOrEmpty(hint);
            _eventBacking.SetActive(ranked || hasHint);
            _wantedStars.gameObject.SetActive(wanted);
            if (!_eventBacking.activeSelf) return;
            var box = (RectTransform)_eventBacking.transform;
            var height = ranked && hasHint ? 58f : 34f;
            var alerted = race.AlertSecondsRemaining > 0f;
            var timer = alerted ? 1f - race.AlertSecondsRemaining / StreetCompetition.AlertSeconds :
                race.BustProgress > 0f ? race.BustProgress :
                race.EscapeProgress > 0f ? race.EscapeProgress :
                race.RamThreat ? race.RamProgress : race.GunThreat ? race.AimProgress : race.NextStarProgress;
            var timing = (wanted || alerted) && timer > 0f;
            Color tint = race.BustProgress > 0 || race.RamThreat || race.GunThreat ? new Color32(255, 126, 105, 255) :
                race.EscapeProgress > 0 ? Accent : CoastalHudTheme.Amber;
            var track = (RectTransform)_chaseClock.parent;
            track.gameObject.SetActive(timing);
            if (timing)
            {
                track.anchoredPosition = new Vector2(track.anchoredPosition.x, 5f - height);
                _chaseFill.color = tint;
                SetFill(_chaseClock, timer);
            }
            if (box.sizeDelta.y != height) box.sizeDelta = new Vector2(box.sizeDelta.x, height);
            _eventLabel.gameObject.SetActive(hasHint);
            _raceRank.gameObject.SetActive(ranked);
            if (hasHint) SetText(_eventLabel, hint);
            if (ranked)
            {
                SetText(_raceRank, string.IsNullOrEmpty(status) ? "Police chase" : status);
                var y = hasHint ? 29f : 4f;
                var width = box.sizeDelta.x - 20f;
                var x = 10f;
                if (wanted)
                {
                    // Share the existing status row so navigation and hit receipts stay visible.
                    width = Mathf.Min(width, 310f);
                    x = (box.sizeDelta.x - width) * .5f;
                    _wantedStars.rectTransform.anchoredPosition = new Vector2(x, -y - 3f);
                    if (_wantedStars.value != race.WantedLevel || _wantedStars.starFade != race.StarFade)
                    {
                        _wantedStars.value = race.WantedLevel;
                        _wantedStars.starFade = race.StarFade;
                        _wantedStars.SetVerticesDirty();
                    }
                    var reserved = _wantedStars.rectTransform.sizeDelta.x + 8f;
                    x += reserved;
                    width -= reserved;
                }
                _raceRank.color = wanted || alerted ? tint : Accent;
                _raceRank.rectTransform.anchoredPosition = new Vector2(x, -y);
                _raceRank.rectTransform.sizeDelta = new Vector2(width, 26f);
            }
        }

        private void RefreshDriveCard(ImpactMission course, string caption, bool combo)
        {
            bool trial = _session.IsTrial;
            bool timed = _session.IsTimed;
            var elapsed = Mathf.FloorToInt(_session.ElapsedSeconds);
            var limit = Mathf.CeilToInt(_session.RunLimit);
            int remaining = Mathf.Max(0, limit - elapsed);
            bool warning = timed && remaining <= 10;
            string clock = warning ? $"{remaining}s left" : trial && !_session.CareerSprint
                ? $"{elapsed / 60}:{elapsed % 60:00} / {limit / 60}:{limit % 60:00}"
                : timed ? $"{remaining / 60:00}:{remaining % 60:00}" : $"{elapsed / 60:00}:{elapsed % 60:00}";
            SetText(_timer, clock);
            _timer.color = warning ? new Color32(255, 133, 99, 255) : White;
            SetText(_modeCaption, _session.DrivingDemoActive ? "Driving demo" : _session.IsDuel ? "Wi-Fi race" :
                _session.InCareer ? $"Mission {_session.CareerIndex+1:00}" : trial ? _session.DailyTrial ? "Daily race" : "Street race" :
                _session.TrackingDaily ? "Daily drive" : course != null ? "Impact Run" : "Free Drive");

            if (trial) caption = "Gates";
            Color color = combo ? CoastalHudTheme.Amber : Muted;
            if (_session.InCareer && _session.Goal.DriveTarget > 0)
            {
                bool covered = _session.DriveMeters >= _session.Goal.DriveTarget;
                caption = covered ? "Drive done" : "Distance";
                color = covered ? Accent : CoastalHudTheme.Amber;
            }
            else if ((_session.InCareer && course != null) || _session.TrackingDaily)
            {
                var goal = _session.TrackingDaily ? _session.TrackedGoal : _session.Goal;
                var value = goal.Progress(_session);
                var count = $"{Mathf.Min(value, goal.Target)}/{goal.Target}";
                bool ready = !goal.Trial && value >= goal.Target;
                caption = goal.Goal switch
                {
                    CoastGoal.Targets => ready ? $"{count}  Finish" : $"Hits {count}",
                    CoastGoal.Score => ready ? "Finish run" : $"Goal {goal.Target}",
                    CoastGoal.Sprint => "Gates",
                    CoastGoal.Podium => goal.Target == 1 ? "Finish first" : $"Top {goal.Target}",
                    CoastGoal.Hits => $"Hits {count}",
                    CoastGoal.Escape => $"Escape {count}",
                    CoastGoal.Trick => $"Tricks {count}",
                    CoastGoal.Distance => count + " m",
                    CoastGoal.Speed => count + " km/h",
                    _ => caption
                };
                color = ready ? Accent : CoastalHudTheme.Amber;
            }
            SetText(_scoreCaption, caption);
            _scoreCaption.color = color;
        }

        private string DailyInstruction(bool finished = false)
        {
            if (_session.DailyExpired) return "Daily reset  /  Pick a new challenge at Home";
            var task = _session.TrackedGoal;
            var progress = task.Progress(_session);
            if (progress < task.Target) return finished ? $"{task.Title}  /  {progress} of {task.Target}" : task.Objective;
            if (_session.DailyPaid) return "Challenge complete  /  Already paid today";
            if (finished) return $"{task.Title}  /  Complete";
            return _session.Phase == CarCrashHudInput.RunPhase.Paused
                ? "Goal met  /  End drive for 200 credits"
                : "Goal met  /  Pause and end drive for 200 credits";
        }

        private float _repairHintUntil;
        private bool _wasPowerLimited;

        private string CareerDistance(CoastEvent entry) =>
            $"{Mathf.Min((int)_session.DriveMeters, entry.DriveTarget)}/{entry.DriveTarget} m";

        private string PaceProgress(CoastEvent entry) =>
            $"{Mathf.Min(entry.Progress(_session), entry.Target)} / {entry.Target} m at {entry.PaceKmh}+ km/h";

        private string DrivingInstruction(ImpactMission course, int hits, bool ranked)
        {
            if (_session.scoring.PowerLimited && !_wasPowerLimited) _repairHintUntil = _session.ElapsedSeconds + 3f;
            _wasPowerLimited = _session.scoring.PowerLimited;
            if (_session.Coast.Airborne) return _session.Coast.Hint;
            if (_session.scoring.PowerLimited && _session.ElapsedSeconds < _repairHintUntil)
                return Application.isMobilePlatform ? "Low power   •   Tap reset to repair" : "Low power   •   Press R to repair";
            if (_session.RecoverySuggested)
                return Application.isMobilePlatform ? "Stuck? Tap the reset arrow next to pause" : "Press R to recover";
            if (_session.DrivingDemoActive) return _session.DrivingDemoHint;
            if (course != null)
            {
                if (_session.ElapsedSeconds < 4f && course.PassedCheckpoints == 0)
                {
                    if (_session.InCareer) return _session.Goal.Objective;
                    if (ranked) return "";
                }
                return course.Hint(_session.vehicle.transform);
            }
            var navigation = _session.Navigation.Hint;
            if (!string.IsNullOrEmpty(navigation)) return TitleCase(navigation).Replace("Km/H", "km/h").Replace(" In ", " in ");
            if (_session.TrackingDaily)
            {
                var task = _session.TrackedGoal;
                if (_session.DailyExpired || task.Progress(_session) >= task.Target || _session.ElapsedSeconds < 5f ||
                    string.IsNullOrEmpty(_session.Coast.Hint))
                    return DailyInstruction();
            }
            var ramp = _session.Coast.Hint;
            if (_session.InCareer)
            {
                var entry = _session.Goal;
                var value = entry.Progress(_session);
                if (entry.DriveTarget > 0 && value >= entry.Target && _session.DriveMeters < entry.DriveTarget)
                {
                    var done = entry.Goal switch
                    {
                        CoastGoal.Launch => "Jump landed",
                        CoastGoal.Trick => "Trick landed",
                        CoastGoal.Heat => "Star earned",
                        CoastGoal.Combo => "Chain complete",
                        CoastGoal.Points => "Score reached",
                        _ => "Hits complete"
                    };
                    return $"{done}   •   Drive {entry.DriveTarget - (int)_session.DriveMeters} m more";
                }
                // Keep the goal and its progress in a single sentence. Contextual
                // instructions replace it only while the player needs to act.
                return entry.Goal switch
                {
                    CoastGoal.Speed => (_session.AtPace ? "On pace" : value > 0 ? "Speed up" : "Drive") +
                        "   •   " + PaceProgress(entry),
                    CoastGoal.Points => $"Score   {value:N0} / {entry.Target:N0} points",
                    CoastGoal.Launch => $"Jump {entry.Target} m   •   Hit the ramp at {entry.JumpSpeed}+ km/h",
                    CoastGoal.Trick => $"Land tricks   {value}/{entry.Target}   •   Tap Trick in the air",
                    CoastGoal.Distance => $"Drive   {value:N0} / {entry.Target:N0} m",
                    CoastGoal.Hits => $"Smash cars or props   {value} / {entry.Target}",
                    CoastGoal.Combo => $"Chain {entry.Target} hits   •   5s between hits   •   Best {value}",
                    CoastGoal.Heat when !ranked => "Smash a car or prop to alert police",
                    CoastGoal.Heat => $"Stay in sight   •   Wanted {value} / {entry.Target}",
                    CoastGoal.Escape when !ranked => "Smash a car or prop to alert police",
                    CoastGoal.Escape => $"Hide for 5s   •   Escapes {value} / {entry.Target}",
                    _ => entry.Objective
                };
            }
            if (!string.IsNullOrEmpty(ramp)) return ramp;
            if (ranked) return "";
            return hits == 0 && _session.ElapsedSeconds < 5f ? "Chain hits to earn up to 3x points" : "";
        }

        private void BuildCareerReport()
        {
            _careerReport=Group(_safe,"Career debrief");
            Dim(_careerReport.transform);
            var w=Mathf.Min(_width-32,472);
            var h=Mathf.Min(430,_height-26);
            var panel=Shape(_careerReport.transform,"Mission summary",(_width-w)/2,(_height-h)/2,w,h,
                RacingHudGraphic.Shape.Panel,NightPanel).transform;
            var inner=w-40;
            var scale=(h-170f)/260f;
            _careerHeadline=FitLine(Label(panel,"",20,20*scale,inner,43*scale,29,Accent),17);
            _careerDetails=FitLine(Label(panel,"",20,67*scale,inner,35*scale,19,Frost),13);
            Rule(panel,20,111*scale,inner);
            _careerPoints=FitLine(Label(panel,"",20,122*scale,inner,52*scale,32,CoastalHudTheme.Amber),15);
            _careerAdvice=FitLine(Label(panel,"",20,174*scale,inner,46*scale,16,Mist),11);
            _careerCreditHint=FitLine(Label(panel,"Spend credits on cars and upgrades in the Garage.",
                20,223*scale,inner,24*scale,15,Accent),11);
            HubButton(panel,"Return to career","Career map",20,h-170,inner,52,
                ()=>LeaveCompletedRun(_session.ReturnToCareer),true);
            HubButton(panel,"Retry career","Retry",20,h-109,inner,43,_session.RestartRun);
            HubButton(panel,"Career home","Home",20,h-57,inner,43,()=>LeaveCompletedRun(_session.ReturnHome));
        }

        private void ShowCareerReport()
        {
            var e=_session.Goal;
            SetText(_careerHeadline,_session.GoalAchieved ? "Mission complete" :
                _session.Mission.TimedOut ? "Time’s up" : "Try again");
            _careerHeadline.color=_session.GoalAchieved ? Accent : Energy;
            SetText(_careerDetails,$"{e.Index+1:00}   /   {e.Title}");
            SetText(_careerPoints,_session.Earnings);
            int value = e.Progress(_session);
            var progress = $"{value:N0} / {e.Target:N0}";
            string stats = e.Goal switch
            {
                CoastGoal.Visit => (_session.GoalAchieved ? "Reached " : "Destination   ") +
                    TitleCase(CityRoadNetwork.Places[e.Route].name),
                CoastGoal.Speed => PaceProgress(e),
                CoastGoal.Distance => $"Distance   {progress} m",
                CoastGoal.Launch => $"Longest jump   {progress} m",
                CoastGoal.Trick => $"Tricks landed   {progress}",
                CoastGoal.Heat => $"Peak wanted level   {progress}",
                CoastGoal.Escape => $"Escapes   {progress}",
                CoastGoal.Combo => $"Longest chain   {progress} hits",
                CoastGoal.Hits or CoastGoal.Targets => $"Hits   {progress}",
                CoastGoal.Sprint => $"Time   {TimeTrialCareer.Format(_session.ElapsedSeconds)}   /   {e.Target}s goal",
                CoastGoal.Podium => $"Position   P{value}   /   Top {e.Target}",
                _ => $"Points   {progress}"
            };
            if (e.DriveTarget > 0) stats += "   •   Drive " + CareerDistance(e);
            var detail = _session.GoalAchieved ? $"Balance   /   {CarCrashHudInput.Credits(CoastWallet.Balance)}" :
                _session.CareerSprint && _session.Mission.TimedOut ? "Deadline missed   •   Retry to beat the clock" : e.Objective;
            SetText(_careerAdvice, stats + "\n" + detail);
            _careerCreditHint.gameObject.SetActive(_session.GoalAchieved);
        }
    }
}
