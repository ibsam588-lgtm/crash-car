using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudView
    {
        private GameObject _careerReport;
        private Text _raceRank, _careerHeadline, _careerDetails, _careerPoints, _careerAdvice;

        private void BuildLiveProgress(Transform root, float width, float top)
        {
            var panel = Shape(root, "Navigation hint background", (_width - width) * .5f, top, width, 36,
                RacingHudGraphic.Shape.Panel, NightPanel);
            panel.cornerRadius = 13;
            _eventBacking = panel.gameObject;
            _eventLabel = FitLine(Label(panel.transform, "", 10, 3, width - 20, 28, 16, White, TextAnchor.MiddleCenter), 11);
            _raceRank = FitLine(Label(panel.transform, "", 10, 29, width - 20, 26, 15, Accent, TextAnchor.MiddleCenter), 11);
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
            var ranked = !string.IsNullOrEmpty(status);
            var hint = DrivingInstruction(course, hits, ranked);
            var hasHint = !string.IsNullOrEmpty(hint);
            _eventBacking.SetActive(ranked || hasHint);
            if (!_eventBacking.activeSelf) return;
            var box = (RectTransform)_eventBacking.transform;
            var height = ranked && hasHint ? 58f : 34f;
            if (box.sizeDelta.y != height) box.sizeDelta = new Vector2(box.sizeDelta.x, height);
            _eventLabel.gameObject.SetActive(hasHint);
            _raceRank.gameObject.SetActive(ranked);
            if (hasHint) SetText(_eventLabel, hint);
            if (ranked)
            {
                SetText(_raceRank, status);
                _raceRank.color = race.WantedLevel > 0 ? CoastalHudTheme.Amber : Accent;
                _raceRank.rectTransform.anchoredPosition = new Vector2(10, hasHint ? -29 : -4);
            }
        }

        private string DrivingInstruction(ImpactMission course, int hits, bool ranked)
        {
            if (_session.RecoverySuggested)
                return Application.isMobilePlatform ? "Stuck? Tap the reset arrow next to pause" : "Press R to recover";
            if (_session.DrivingDemoActive) return _session.DrivingDemoHint;
            if (_session.Coast.Airborne) return _session.Coast.Hint;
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
            if (!string.IsNullOrEmpty(navigation)) return TitleCase(navigation);
            var ramp = _session.Coast.Hint;
            if (_session.InCareer)
            {
                var entry = _session.Goal;
                var value = entry.Progress(_session);
                // Keep the goal and its progress in a single sentence. Contextual
                // instructions replace it only while the player needs to act.
                return entry.Goal switch
                {
                    CoastGoal.Launch => $"Jump {entry.Target} m   •   Hit the ramp at {5 * Mathf.CeilToInt(entry.Target * .5f)}+ km/h",
                    CoastGoal.Trick => $"Land tricks   {value}/{entry.Target}   •   Tap Trick in the air",
                    CoastGoal.Distance => $"Drive   {value:N0} / {entry.Target:N0} m",
                    CoastGoal.Hits => $"Smash cars or props   {value} / {entry.Target}",
                    CoastGoal.Combo => $"Chain {entry.Target} hits   •   Best {value}",
                    CoastGoal.Escape => $"Escape the police   {value} / {entry.Target}",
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
            _careerHeadline=FitLine(Label(panel,"",20,20,inner,43,29,Accent),17);
            _careerDetails=FitLine(Label(panel,"",20,67,inner,35,19,Frost),13);
            Rule(panel,20,111,inner);
            _careerPoints=FitLine(Label(panel,"",20,122,inner,52,32,CoastalHudTheme.Amber),15);
            _careerAdvice=FitLine(Label(panel,"",20,182,inner,48,16,Mist),11);
            HubButton(panel,"Return to career","Career map",20,h-170,inner,52,
                ()=>LeaveCompletedRun(_session.ReturnToCareer),true);
            HubButton(panel,"Retry career","Retry",20,h-109,inner,43,_session.RestartRun);
            HubButton(panel,"Career home","Home",20,h-57,inner,43,()=>LeaveCompletedRun(_session.ReturnHome));
        }

        private void ShowCareerReport()
        {
            var e=_session.Goal;
            SetText(_careerHeadline,_session.GoalAchieved ? "Mission complete" : "Try again");
            _careerHeadline.color=_session.GoalAchieved ? Accent : Energy;
            SetText(_careerDetails,$"{e.Index+1:00}   /   {e.Title}");
            SetText(_careerPoints,_session.Earnings);
            string stats=e.Trial ? $"P{_session.Competition.Position}     /     {TimeTrialCareer.Format(_session.ElapsedSeconds)}" :
                _session.IsMission ? $"{_session.Mission.Score} points   /   {_session.Mission.Hits} hits" :
                $"{_session.scoring.Score:N0} points   /   {_session.Coast.Tricks} "+(_session.Coast.Tricks==1 ? "trick" : "tricks");
            SetText(_careerAdvice,stats+"\n"+(_session.GoalAchieved ? $"Balance   /   {CoastWallet.Balance:N0} CR" : e.Objective));
        }
    }
}
