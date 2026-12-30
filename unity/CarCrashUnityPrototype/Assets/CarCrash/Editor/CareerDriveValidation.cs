using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CarCrash;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;
using Phase = CarCrash.CarCrashHudInput.RunPhase;

namespace CarCrashEditor
{
    // -batchmode -executeMethod CarCrashEditor.CareerDriveValidation.Validate (without -quit)
    [InitializeOnLoad]
    public static class CareerDriveValidation
    {
        private const string Active = "CarCrash.CareerDriveQA";
        private const int Mission = 1; // 02, Open it up
        private static readonly List<string> Checks = new();
        private static IEnumerator _run;
        private static double _deadline;
        private static CarCrashHudInput _game;
        private static string _stage;

        [Serializable] private sealed class Report
        {
            public bool passed;
            public string[] checks;
            public string failure;
        }

        static CareerDriveValidation()
        {
            if (SessionState.GetBool(Active, false)) Attach();
        }

        public static void Validate()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Career QA requires the batch wallet sandbox.");
            Directory.CreateDirectory("Builds/Validation");
            EditorSceneManager.OpenScene("Assets/CarCrash/Scenes/ImpactRunPrototype.unity");
            SessionState.SetBool(Active, true);
            Attach();
            EditorApplication.isPlaying = true;
        }

        private static void Attach()
        {
            _deadline = EditorApplication.timeSinceStartup + 180;
            _run = Run();
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static void Tick()
        {
            string failure = null;
            try
            {
                if (EditorApplication.timeSinceStartup > _deadline) throw new TimeoutException();
                if (!EditorApplication.isPlaying || EditorApplication.isCompiling || _run.MoveNext()) return;
            }
            catch (Exception error) { failure = _stage + " / " + error; }

            EditorApplication.update -= Tick;
            SessionState.EraseBool(Active);
            Time.captureFramerate = 0;
            var result = new Report { passed = failure == null, checks = Checks.ToArray(), failure = failure };
            File.WriteAllText("Builds/Validation/career-drive-qa.json", JsonUtility.ToJson(result, true));
            Debug.Log("CAREER_DRIVE_QA_" + (result.passed ? "PASS " : "FAIL ") + JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed ? 0 : 1);
        }

        private static void Check(bool success, string message)
        {
            if (!success) throw new InvalidOperationException(message);
            Checks.Add(_stage + " / " + message);
        }

        private static IEnumerable BeginAttempt(bool retry)
        {
            int previous = retry ? _game.gameObject.scene.handle : -1;
            if (retry) _game.RestartRun();
            while ((_game = Object.FindFirstObjectByType<CarCrashHudInput>()) == null ||
                _game.gameObject.scene.handle == previous || _game.Hud == null) yield return null;

            Time.captureFramerate = 30;
            AudioListener.volume = 0;
            _game.SendMessage("OnApplicationFocus", true);
            // Use a clear stretch of the avenue away from ramps and discoveries.
            // Selecting directly here leaves the saved garage selection alone.
            foreach (var car in Object.FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None))
                car.gameObject.SetActive(false);
            if (_game.Garage.SelectedIndex != 0) _game.Garage.Select(0);
            if (!retry) _game.StartCareer(Mission);
            Check(_game.Phase == Phase.Countdown && _game.CareerIndex == Mission &&
                _game.Goal.PaceKmh == 65 && _game.Goal.Target == 500, "Countdown starts the 500 m, 65 km/h mission");
            _game.vehicle.RecoverAt(new Vector3(-.85f, .14f, 25f), Quaternion.identity);
            while (_game.Phase == Phase.Countdown || (_game.Phase == Phase.Driving && _game.ElapsedSeconds < .75f))
                yield return null;
            Check(_game.Phase == Phase.Driving && !_game.Hud.GasHeld && _game.DriveMeters == 0f &&
                _game.PeakSpeed == 0f && _game.Goal.Progress(_game) == 0 && !_game.GoalAchieved,
                "Idle start has no carried input, speed, distance or completion");
        }

        private static void EndIncomplete()
        {
            _game.EndSession();
            Check(_game.Phase == Phase.Results && !_game.GoalAchieved && !CoastCareer.Done(Mission),
                "Ending early leaves the mission incomplete");
        }

        private static void Accelerate()
        {
            var pedal = GameObject.Find("Accelerator pedal");
            ExecuteEvents.Execute(pedal, new PointerEventData(EventSystem.current) { pointerId = 71 },
                ExecuteEvents.pointerDownHandler);
            Check(_game.Hud.GasHeld, "The accelerator accepts a press");
        }

        private static IEnumerator Run()
        {
            _stage = "No throttle";
            foreach (var frame in BeginAttempt(false)) yield return frame;
            int balance = CoastWallet.Balance;
            _game.scoring.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60f);
            Check(_game.scoring.Hits == 0 && _game.scoring.Score == 0, "Idle impacts score nothing");
            var body = _game.vehicle.GetComponent<Rigidbody>();
            body.linearVelocity = Vector3.forward * 26f;
            float rawPeak = 0f, until = Time.time + .75f;
            while (_game.Phase == Phase.Driving && Time.time < until)
            {
                yield return null;
                rawPeak = Mathf.Max(rawPeak, _game.vehicle.SpeedKmh);
            }
            Check(rawPeak > _game.Goal.PaceKmh, $"Peak without gas was {rawPeak:F1} km/h at {body.position}");
            Check(_game.Phase == Phase.Driving && _game.DriveMeters == 0f && _game.PeakSpeed == 0f &&
                _game.Goal.Progress(_game) == 0 && !_game.Goal.Passed(_game), "An external shove earns no progress");
            EndIncomplete();
            Check(_game.DriveCoins == 0 && CoastWallet.Balance == balance, "No idle payout");

            _stage = "Retry with accelerator";
            foreach (var frame in BeginAttempt(true)) yield return frame;
            Accelerate();
            while (_game.Phase == Phase.Driving && _game.Goal.Progress(_game) < 20 && _game.ElapsedSeconds < 12f)
                yield return null;
            int progress = _game.Goal.Progress(_game);
            float distance = _game.DriveMeters;
            Check(_game.Phase == Phase.Driving && _game.PeakSpeed >= _game.Goal.PaceKmh &&
                progress >= 20 && progress < _game.Goal.Target && distance > progress && !_game.Goal.Passed(_game),
                $"Crossing 65 km/h leaves the mission active at {progress} qualifying metres of {distance:F1} m driven");
            _game.PauseRun();
            int pausedFrame = Time.frameCount;
            while (Time.frameCount - pausedFrame < 10) yield return null;
            Check(_game.Phase == Phase.Paused && !_game.Hud.GasHeld && _game.DriveMeters == distance &&
                _game.Goal.Progress(_game) == progress, "Pause releases the pedal and freezes progress");
            EndIncomplete();

            _stage = "Retry after partial progress";
            foreach (var frame in BeginAttempt(true)) yield return frame;
            Accelerate();
            until = Time.time + 30f;
            while (_game.Phase == Phase.Driving && Time.time < until) yield return null;
            Check(_game.Phase == Phase.Results && _game.GoalAchieved && _game.PaceMeters >= _game.Goal.Target &&
                _game.PaceMeters < _game.Goal.Target + 4f, $"Finished on target at {_game.PaceMeters:F1} m");
            Check(_game.DriveCoins >= _game.Goal.Reward && CoastCareer.Done(Mission) &&
                CoastCareer.Complete(Mission) == 0, "First clear pays once");
        }
    }
}
