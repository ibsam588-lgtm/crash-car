using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using CarCrash;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CarCrashEditor
{
    // -batchmode -executeMethod CarCrashEditor.PatrolPickupValidation.Validate (without -quit)
    [InitializeOnLoad]
    public static class PatrolPickupValidation
    {
        private const string Active = "CarCrash.PatrolPickupQA";
        private static readonly string[] Keys = { CarCrashHudInput.DrivingDemoSeenKey, "CarCrash.Vehicle",
            "CarCrash.ExploredPlaces", "CarCrash.BestImpactScore" };
        private static readonly List<string> Checks = new();
        private static IEnumerator _run;
        private static double _deadline;
        private static string _stage;

        [Serializable] private sealed class Report
        {
            public bool passed;
            public string[] checks;
            public string failure;
        }

        static PatrolPickupValidation()
        {
            if (SessionState.GetBool(Active, false)) Attach();
        }

        public static void Validate()
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run pickup QA in a dedicated batch editor.");
            Directory.CreateDirectory("Builds/Validation");
            EditorSceneManager.OpenScene("Assets/CarCrash/Scenes/ImpactRunPrototype.unity");
            foreach (var key in Keys)
            {
                SessionState.SetBool(Active + "Has" + key, PlayerPrefs.HasKey(key));
                SessionState.SetInt(Active + key, PlayerPrefs.GetInt(key));
            }
            SessionState.SetFloat(Active + "Sound", AudioListener.volume);
            PlayerPrefs.SetInt(CarCrashHudInput.DrivingDemoSeenKey, 1);
            PlayerPrefs.SetInt("CarCrash.Vehicle", 0);
            SessionState.SetBool(Active, true);
            Attach();
            EditorApplication.isPlaying = true;
        }

        private static void Attach()
        {
            _deadline = EditorApplication.timeSinceStartup + 240;
            _stage = "Race";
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
            SessionState.SetBool(Active, false);
            AudioListener.volume = SessionState.GetFloat(Active + "Sound", 1);
            foreach (var key in Keys)
            {
                if (SessionState.GetBool(Active + "Has" + key, false)) PlayerPrefs.SetInt(key, SessionState.GetInt(Active + key, 0));
                else PlayerPrefs.DeleteKey(key);
                SessionState.EraseBool(Active + "Has" + key);
                SessionState.EraseInt(Active + key);
            }
            PlayerPrefs.Save();
            var result = new Report { passed = failure == null, checks = Checks.ToArray(), failure = failure };
            File.WriteAllText("Builds/Validation/patrol-pickup-qa.json", JsonUtility.ToJson(result, true));
            Debug.Log("PATROL_PICKUP_QA_" + (result.passed ? "PASS " : "FAIL ") + JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed ? 0 : 1);
        }

        private static void Check(bool success, string check)
        {
            if (!success) throw new InvalidOperationException(check);
            Checks.Add(_stage + " / " + check);
            Debug.Log("[Patrol pickup] " + Checks[Checks.Count - 1]);
        }

        private const float LaneX = 291f;
        private static void Cruise(Rigidbody driver, float speed)
        {
            driver.linearVelocity = new Vector3(0f, driver.linearVelocity.y, speed);
        }

        private static IEnumerator Run()
        {
            CarCrashHudInput game;
            while ((game = Object.FindFirstObjectByType<CarCrashHudInput>()) == null || game.Hud == null)
                yield return null;
            AudioListener.volume = 0;
            game.SendMessage("OnApplicationFocus", true);
            game.StartTimeTrial();
            game.BeginRun();
            while (game.Phase != CarCrashHudInput.RunPhase.Driving) yield return null;
            var start = Time.time;
            while (Time.time - start < 4f)
            {
                if (game.Competition.TryGetStarPickup(out _)) throw new InvalidOperationException("Pickup in street race");
                yield return null;
            }
            Check(game.IsTrial && game.Competition.StarsCollected == 0, "No pickup during a race");

            _stage = "Free Drive";
            var previous = game;
            game.ReturnHome();
            while ((game = Object.FindFirstObjectByType<CarCrashHudInput>()) == null || game == previous || game.Hud == null)
                yield return null;
            game.SendMessage("OnApplicationFocus", true);
            foreach (var traffic in Object.FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None))
                traffic.gameObject.SetActive(false);
            game.StartFreeDrive();
            while (game.Phase != CarCrashHudInput.RunPhase.Driving) yield return null;
            var police = game.Competition;
            var player = game.vehicle.GetComponent<Rigidbody>();
            Check(!police.TryGetStarPickup(out _) && police.StarsCollected == 0,
                "An ordinary drive begins without police pickups");

            foreach (var frame in Collect(game, player, 1, -260f)) yield return frame;
            foreach (var frame in Collect(game, player, 2, -80f)) yield return frame;
            foreach (var frame in Miss(game, player)) yield return frame;
        }

        private static IEnumerable Dispatch(CarCrashHudInput game, Rigidbody player, int level, float z)
        {
            var police = game.Competition;
            game.vehicle.RecoverAt(new Vector3(LaneX, .14f, z), Quaternion.identity);
            var start = Time.time;
            while (Time.time - start < .5f) yield return null;
            game.scoring.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60);
            start = Time.time;
            while (police.WantedLevel == 0 && Time.time - start < StreetCompetition.AlertSeconds + 1f)
            {
                if (police.TryGetStarPickup(out _)) throw new InvalidOperationException("Pickup before first star");
                yield return null;
            }
            Check(police.WantedLevel == 1 && police.TryGetPursuer(0, out _) && !police.TryGetStarPickup(out _),
                "Dispatch precedes the first pickup");

            // Below the attack and pickup thresholds, but fast enough to avoid arrest.
            start = Time.time;
            while (police.WantedLevel < level && Time.time - start < StreetCompetition.EscalationSeconds + 2f)
            {
                Cruise(player, 4.8f);
                if (police.TryGetStarPickup(out _)) throw new InvalidOperationException("Pickup at crawling speed");
                yield return null;
            }
            var accelerated = Time.time;
            while (!police.TryGetStarPickup(out _) && Time.time - accelerated < 7f)
            {
                Cruise(player, 12f);
                yield return null;
            }
            Check(police.WantedLevel == level && police.TryGetStarPickup(out var point) &&
                point.z > player.position.z + 6f && Mathf.Abs(point.x - player.position.x) > 2f &&
                Mathf.Abs(point.x - 296f) < CityRoadNetwork.AvenueHalfWidth,
                $"A pickup appears ahead in a different lane at wanted level {level}");
        }

        private static IEnumerable Collect(CarCrashHudInput game, Rigidbody player, int level, float z)
        {
            _stage = $"Collect at level {level}";
            var police = game.Competition;
            foreach (var frame in Dispatch(game, player, level, z)) yield return frame;
            police.TryGetStarPickup(out var pickup);
            int collected = police.StarsCollected, escapes = police.Escapes, credits = police.EscapeCredits;
            int hits = game.scoring.Hits, score = game.scoring.Score;

            // Stage the approach, not the pickup. Only normal physics motion
            // carries the vehicle through its detection radius.
            game.vehicle.RecoverAt(new Vector3(pickup.x, .14f, pickup.z - 12f), Quaternion.identity);
            var start = Time.time;
            while (Time.time - start < .35f) yield return null;
            Check(police.StarsCollected == collected && police.TryGetStarPickup(out var current) && current == pickup,
                "Staging clear of the marker grants nothing");
            start = Time.time;
            while (police.StarsCollected == collected && Time.time - start < 2f)
            {
                Cruise(player, 13f);
                yield return null;
            }
            Check(police.StarsCollected == collected + 1 && police.WantedLevel == level - 1 &&
                !police.TryGetStarPickup(out _) && Mathf.Abs(player.position.z - pickup.z) < 6f,
                "Driving through the pickup removes exactly one star and consumes the marker");
            start = Time.time;
            while (Time.time - start < .65f)
            {
                Cruise(player, 10f);
                yield return null;
            }
            Check(police.StarsCollected == collected + 1 && !police.TryGetStarPickup(out _) &&
                game.scoring.Hits == hits && game.scoring.Score == score,
                "Passing through never repeats the pickup or adds crash points");
            if (level == 1)
            {
                Check(police.Escapes == escapes + 1 && police.EscapeCredits == credits + 80 &&
                    !police.TryGetPursuer(0, out _) && GameObject.Find("Wanted stars") == null,
                    "Collecting the last star ends the pursuit with one normal payout");
                yield break;
            }

            Check(police.WantedLevel == 1 && police.PeakWanted == 2 &&
                police.TryGetPursuer(0, out _) && !police.TryGetPursuer(1, out _) &&
                police.Escapes == escapes && police.EscapeCredits == credits,
                "At two stars only the interceptor withdraws and no early reward is paid");
            game.vehicle.RecoverAt(new Vector3(-230f, .18f, 560f), Quaternion.identity);
            start = Time.time;
            while (police.WantedLevel > 0 && Time.time - start < 6f) yield return null;
            Check(police.WantedLevel == 0 && police.Escapes == escapes + 1 && police.EscapeCredits == credits + 110,
                "A subsequent escape keeps the two-star reward");
        }

        private static IEnumerable Miss(CarCrashHudInput game, Rigidbody player)
        {
            _stage = "Miss and cooldown";
            var police = game.Competition;
            foreach (var frame in Dispatch(game, player, 1, 180f)) yield return frame;
            police.TryGetStarPickup(out var pickup);
            int collected = police.StarsCollected, credits = police.EscapeCredits;
            game.PauseRun();
            var pause = Time.realtimeSinceStartup;
            while (Time.realtimeSinceStartup - pause < 1.5f) yield return null;
            game.ResumeRun();
            Check(police.TryGetStarPickup(out var after) && after == pickup && police.StarsCollected == collected,
                "Pause preserves the pending marker");

            var start = Time.time;
            // Stay in the original lane. Slowing down also cancels a rear ram.
            game.vehicle.RecoverAt(new Vector3(LaneX, .14f, player.position.z + 2f), Quaternion.identity);
            while (Time.time - start < 8.25f)
            {
                Cruise(player, 4.8f);
                yield return null;
            }
            Check(police.TryGetStarPickup(out var pending) && pending == pickup,
                "The pause did not use up the pickup lifetime");
            while (Time.time - start < 9.5f)
            {
                Cruise(player, 4.8f);
                yield return null;
            }
            Check(!police.TryGetStarPickup(out _) && police.StarsCollected == collected &&
                police.WantedLevel > 0 && police.EscapeCredits == credits,
                "Missing the pickup lets it expire without collecting or granting rewards");
            while (Time.time - start < 16f && !police.TryGetStarPickup(out _))
            {
                Cruise(player, 12f);
                yield return null;
            }
            Check(Time.time - start >= 13.8f && police.TryGetStarPickup(out var next) && next != pickup,
                "A new pickup appears only after the cooldown");
            game.vehicle.RecoverAt(new Vector3(-230f, .18f, 560f), Quaternion.identity);
            start = Time.time;
            while (police.WantedLevel > 0 && Time.time - start < 6f) yield return null;
            Check(police.WantedLevel == 0 && !police.TryGetStarPickup(out _) && police.StarsCollected == collected,
                "Escaping clears an uncollected marker");
        }
    }
}
