using System;
using System.Net;
using UnityEngine;

namespace CarCrash
{
    public sealed partial class CarCrashHudInput
    {
        public CoastDuel Duel { get; private set; }
        public bool IsDuel => Duel != null && Duel.Started;
        private CompetitionCar _friend;
        private float _penalty;
        private bool _positioned;

        public string ConnectDuel(string address, int pin, int route)
        {
            if (Phase != RunPhase.Home || Duel != null) return "Close your current race first.";
            IPAddress host = null;
            if (address != null && (!IPAddress.TryParse(address, out host) || !CoastDuel.Local(host) ||
                address != host.ToString() || pin < 1000 || pin > 9999))
                return "Enter the host's Wi-Fi address and four-digit code.";
            try
            {
                RestoreUsableRide();
                Duel = new CoastDuel(host, pin, Garage.SelectedIndex, route, Time.realtimeSinceStartup);
                return "";
            }
            catch (Exception) { return "Wi-Fi unavailable. Check local network access."; }
        }
        public void LeaveDuel()
        {
            Duel?.Dispose();
            Duel = null;
        }

        private void StepDuel()
        {
            var now = Time.realtimeSinceStartup;
            var car = vehicle.transform;
            Duel.Tick(now, car.position, car.eulerAngles.y, vehicle.SpeedKmh, Mission.PassedCheckpoints);
            if (Phase == RunPhase.Home)
            {
                if (Duel.Disconnected)
                {
                    LeaveDuel();
                    Hud.DuelFailed();
                }
                else if (Duel.Started)
                {
                    _dailyTrialDay = null;
                    Hud.CloseHub(false);
                    Mode = DriveMode.TimeTrial;
                    Phase = RunPhase.Briefing;
                    BeginRun();
                    var spec = Garage.vehicles[Mathf.Clamp(Duel.Rival, 0, Garage.vehicles.Length - 1)];
                    _friend = new CompetitionCar(spec, "Wi-Fi rival", new Color(.11f,.78f,.73f));
                    _friend.Root.gameObject.SetActive(false);
                }
                return;
            }
            if (_friend == null) return;
            if (Phase == RunPhase.Results)
            {
                Hud.RefreshDuelResult();
                return;
            }
            if (Duel.Disconnected || Duel.RivalTime >= 0)
            {
                _friend.Root.gameObject.SetActive(false);
                return;
            }
            // Reject the final lobby pose before both clients are on the grid.
            if (!_positioned && Vector3.Distance(Duel.Position, SelectedCourse.Start) > 70 && Duel.Gates == 0) return;
            _friend.Root.gameObject.SetActive(true);
            var target = Duel.Position;
            var rotation = Quaternion.Euler(0, Duel.Yaw, 0);
            var distance = Vector3.Distance(target, car.position);
            if (distance < 4f)
                target += rotation * Vector3.right * ((Duel.Host ? -1 : 1) * (4 - distance) * .75f);
            var t = !_positioned || Vector3.Distance(target, _friend.Root.position) > 15 ? 1f :
                1f - Mathf.Exp(-17 * Time.unscaledDeltaTime);
            _friend.Move(Vector3.Lerp(_friend.Root.position, target, t), Quaternion.Slerp(_friend.Root.rotation, rotation, t),
                Duel.Speed / 3.6f, Time.deltaTime);
            _positioned = true;
        }

        public string DuelStatus
        {
            get
            {
                if (Duel.RivalTime == 0) return "Rival retired";
                if (Duel.RivalTime > 0)
                {
                    if (Phase != RunPhase.Results) return "Rival finished  /  " + TimeTrialCareer.Format(Duel.RivalTime);
                    var result = !Mission.Completed || ElapsedSeconds > Duel.RivalTime ? "Rival wins" :
                        ElapsedSeconds < Duel.RivalTime ? "You win" : "Tie";
                    return result + "   /   Rival " + TimeTrialCareer.Format(Duel.RivalTime);
                }
                if (Duel.Disconnected) return "Rival disconnected";
                if (Phase == RunPhase.Results) return "Waiting for your rival to finish";
                return $"Wi-Fi race   /   Rival {Duel.Gates} of {Mission.CheckpointCount} gates";
            }
        }
    }
}
