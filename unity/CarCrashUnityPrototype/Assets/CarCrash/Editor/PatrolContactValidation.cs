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

namespace CarCrashEditor
{
    // -batchmode -executeMethod CarCrashEditor.PatrolContactValidation.Validate (without -quit)
    [InitializeOnLoad]
    public static class PatrolContactValidation
    {
        private const string Active = "CarCrash.PatrolContactQA";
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

        static PatrolContactValidation()
        {
            if (SessionState.GetBool(Active, false)) Attach();
        }

        public static void Validate() => Begin(false);
        public static void ValidateBursts() => Begin(true);

        private static void Begin(bool bursts)
        {
            if (!Application.isBatchMode) throw new InvalidOperationException("Run patrol QA in a dedicated batch editor.");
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
            SessionState.SetBool(Active + "Bursts", bursts);
            SessionState.SetBool(Active, true);
            Attach();
            EditorApplication.isPlaying = true;
        }

        private static void Attach()
        {
            // Several independent alerts and a full five-star chase now run in real time.
            _deadline = EditorApplication.timeSinceStartup + 360;
            _stage = "start Free Drive";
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
            Time.captureFramerate = 0;
            var suite = SessionState.GetBool(Active + "Bursts", false) ? "burst" : "contact";
            var result = new Report { passed = failure == null, checks = Checks.ToArray(), failure = failure };
            File.WriteAllText($"Builds/Validation/patrol-{suite}-qa.json", JsonUtility.ToJson(result, true));
            Debug.Log($"PATROL_{suite.ToUpperInvariant()}_QA_" + (result.passed ? "PASS " : "FAIL ") + JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed ? 0 : 1);
        }

        private static void Check(bool success, string check)
        {
            if (!success) throw new InvalidOperationException(check);
            Checks.Add(_stage + " / " + check);
        }

        private static IEnumerable Dispatch(CarCrashHudInput game, bool testDelay = false)
        {
            var police = game.Competition;
            var began = Time.time;
            game.scoring.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60);
            while (police.AlertSecondsRemaining <= 0f && Time.time - began < 1f) yield return null;
            Check(police.AlertSecondsRemaining > 0f && police.WantedLevel == 0 && !police.TryGetPursuer(0, out _),
                "A smash starts a warning before police or stars appear");
            if (testDelay)
            {
                var left = police.AlertSecondsRemaining;
                game.PauseRun();
                var pause = Time.realtimeSinceStartup;
                while (Time.realtimeSinceStartup - pause < .25f) yield return null;
                Check(police.AlertSecondsRemaining == left, "Pause freezes the warning clock");
                game.ResumeRun();
                while (Time.time - began < StreetCompetition.AlertSeconds * .5f) yield return null;
                for (int i = 0; i < 8; i++) game.scoring.RegisterCityPropBreak(VehicleImpactSurface.Wood, 55);
                yield return null;
                Check(police.WantedLevel == 0 && GameObject.Find("Wanted stars") == null,
                    "Nine quick smashes cannot skip the warning or award instant stars");
            }
            while (police.WantedLevel == 0 && Time.time - began < StreetCompetition.AlertSeconds + 1f)
                yield return null;
            Check(Time.time - began >= StreetCompetition.AlertSeconds - .1f &&
                police.WantedLevel == 1 && police.TryGetPursuer(0, out _) && !police.TryGetPursuer(1, out _),
                $"A single patrol responds after {Time.time - began:F2} s");
        }

        // Keep the real driver rolling just above arrest speed on an empty
        // avenue. Neither the police transforms nor chase timers are staged.
        private static IEnumerable AwaitLevel(StreetCompetition police, Rigidbody player, int level, float firstStar)
        {
            var due = (level - 1) * StreetCompetition.EscalationSeconds;
            while (police.WantedLevel == level - 1 && Time.time - firstStar < due + 3f)
            {
                player.linearVelocity = new Vector3(0, player.linearVelocity.y, 4.8f);
                yield return null;
            }
            var elapsed = Time.time - firstStar;
            Check(elapsed >= due - .2f && police.WantedLevel == level,
                $"Visible pursuit reaches star {level} after {elapsed:F2} s");
            var wait = Time.time;
            while (!police.TryGetPursuer(level - 1, out _) && Time.time - wait < 1f) yield return null;
            var stars = GameObject.Find("Wanted stars")?.GetComponent<RacingHudGraphic>();
            Check(stars != null && stars.value == level && police.TryGetPursuer(level - 1, out _) &&
                !police.TryGetPursuer(level, out _), $"HUD and newest dispatch match level {level}");
        }

        private static IEnumerable CoolDown(CarCrashHudInput game)
        {
            var police = game.Competition;
            var hidden = new Vector3(-230f, .18f, 560f);
            int credits = police.EscapeCredits, escapes = police.Escapes;
            _stage = "Losing stars";
            for (int attempt = 0; attempt < 2; ++attempt)
            {
                // First drop from five to three, then get spotted. On the
                // second attempt the driver must earn a fresh five-second escape.
                var initial = police.WantedLevel;
                game.vehicle.RecoverAt(hidden, Quaternion.identity);
                var start = Time.time;
                for (int second = 1; second <= (attempt == 0 ? 2 : 4); ++second)
                {
                    while (Time.time - start < second + .2f) yield return null;
                    int expected = Mathf.Max(1, initial - second);
                    var stars = GameObject.Find("Wanted stars")?.GetComponent<RacingHudGraphic>();
                    Check(police.WantedLevel == expected && stars != null && stars.value == expected &&
                        !police.TryGetPursuer(expected, out _) && police.TryGetPursuer(0, out _) &&
                        police.PeakWanted == 5 && police.EscapeCredits == credits && police.Escapes == escapes,
                        $"After {second}s unseen the HUD shows {expected} stars, higher units stand down and no credits are paid");
                }
                if (attempt == 0)
                {
                    // The tail can have turned west towards the infield. Stage
                    // on its actual street, clear of its hull and the flank car.
                    Check(police.TryGetPursuer(0, out var tail), "A live tail can reacquire the driver");
                    var sight = Mathf.Abs(tail.x) < 7f
                        ? new Vector3(2.5f, .14f, tail.z + 24f)
                        : new Vector3(tail.x - 24f, .14f, CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, tail.z));
                    game.vehicle.RecoverAt(sight, Quaternion.identity);
                    var spotted = Time.time;
                    while (Time.time - spotted < .4f) yield return null;
                    Check(police.EscapeProgress == 0f && police.WantedLevel == 3 &&
                        police.NextStarProgress > 0f && !police.TryGetPursuer(3, out _) &&
                        police.Escapes == escapes && police.EscapeCredits == credits,
                        "Being spotted resets the escape clock but preserves both lost stars");
                    continue;
                }

                while (police.WantedLevel > 0 && Time.time - start < 6f) yield return null;
                Check(Time.time - start >= 4.8f && police.WantedLevel == 0 && !police.TryGetPursuer(0, out _) &&
                    GameObject.Find("Wanted stars") == null && police.PeakWanted == 5 &&
                    police.Escapes == escapes + 1 && police.EscapeCredits == credits + 200,
                    "Five uninterrupted seconds clear the last star and pay the five-star peak exactly once");
            }
        }

        private static IEnumerable CheckBursts(CarCrashHudInput game, Rigidbody player)
        {
            // Simulate a player holding a steady lane at 54 km/h. Let the actual
            // alert, escalation, flanking logic and physics choose every attack.
            var police = game.Competition;
            var score = game.scoring;
            Time.captureFramerate = 30;
            foreach (var response in new[] { "Hold lane", "Brake", "Cover" })
            {
                _stage = "Passenger / " + response;
                game.vehicle.RecoverAt(new Vector3(-.85f, .14f, 25f), Quaternion.identity);
                var began = Time.time;
                while (Time.time - began < .4f) yield return null;
                var initial = police.PatrolShots;
                foreach (var frame in Dispatch(game)) yield return frame;
                var lowHeatShot = false;
                while (!police.GunThreat && Time.time - began < 42f)
                {
                    if (police.WantedLevel < StreetCompetition.GunnerLevel && police.PatrolShots != initial) lowHeatShot = true;
                    KeepLane(player);
                    yield return null;
                }
                Check(!lowHeatShot && police.GunThreat && police.WantedLevel == 3 && police.PatrolShots == initial,
                    $"First warning at three stars, no early shots (level {police.WantedLevel}, at {player.position})");
                var warning = Time.time;
                var damage = score.DamageRevision;
                var health = score.Damage;
                var points = score.Score;
                var hits = score.Hits;
                var contacted = false;
                while (Time.time - warning < .45f)
                {
                    KeepLane(player);
                    contacted |= police.RamThreat;
                    yield return null;
                }
                Check(police.AimProgress > .1f && police.PatrolShots == initial &&
                    GameObject.Find("Patrol passenger") != null, "Passenger is visible before firing");
                var brake = GameObject.Find("Brake pedal");
                var press = new PointerEventData(EventSystem.current) { pointerId = 173 };
                GameObject shield = null;
                if (response == "Hold lane")
                {
                    var progress = police.AimProgress;
                    game.PauseRun();
                    var paused = Time.realtimeSinceStartup;
                    while (Time.realtimeSinceStartup - paused < .3f) yield return null;
                    Check(police.AimProgress == progress && police.PatrolShots == initial, "Pause freezes the windup");
                    game.ResumeRun();
                }
                else if (response == "Brake")
                    ExecuteEvents.Execute(brake, press, ExecuteEvents.pointerDownHandler);
                else
                {
                    Check(police.TryGetPursuer(2, out var pos), "The flanking patrol is active");
                    shield = new GameObject("QA cover", typeof(BoxCollider));
                    shield.transform.position = (pos + player.position) * .5f + Vector3.up;
                    shield.GetComponent<BoxCollider>().size = new Vector3(.1f, 3f, 10f);
                    Physics.SyncTransforms();
                }

                var early = false;
                while (police.GunThreat && Time.time - warning < 3f)
                {
                    if (response != "Brake") KeepLane(player);
                    contacted |= police.RamThreat;
                    early |= police.PatrolShots > initial && Time.time - warning < StreetCompetition.ShotWarning - .08f;
                    yield return null;
                }
                if (shield != null) Object.Destroy(shield);
                if (response == "Brake") ExecuteEvents.Execute(brake, press, ExecuteEvents.pointerUpHandler);
                Check(!police.GunThreat && !contacted && !early, "Warnings never overlap a ram and give time to react");
                if (response == "Hold lane")
                    Check(police.PatrolShots == initial + 3 && score.DamageRevision == damage + 1 &&
                        score.Damage > health && score.Damage <= health + 4.01f && score.Hits == hits && score.Score == points,
                        "Three shots cause one armor-adjusted hit and no smash reward");
                else
                    Check(police.PatrolShots == initial && score.DamageRevision == damage, response + " prevents all shots and damage");

                game.vehicle.RecoverAt(new Vector3(-230f, .18f, 560f), Quaternion.identity);
                var escape = Time.time;
                while (police.WantedLevel > 0 && Time.time - escape < 6f) yield return null;
                Check(police.WantedLevel == 0 && !police.GunThreat && GameObject.Find("Patrol passenger") == null,
                    "Escaping clears the passenger and pending attack");
            }
        }

        private static void KeepLane(Rigidbody player)
        {
            player.linearVelocity = new Vector3(Mathf.Clamp((-.85f - player.position.x) * 2, -1, 1), player.linearVelocity.y, 15f);
            player.rotation = Quaternion.identity;
            player.angularVelocity = Vector3.zero;
        }

        private static IEnumerator Run()
        {
            CarCrashHudInput game;
            while ((game = Object.FindFirstObjectByType<CarCrashHudInput>()) == null || game.Hud == null)
                yield return null;
            AudioListener.volume = 0;
            game.SendMessage("OnApplicationFocus", true);
            var traffic = Object.FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None);
            foreach (var car in traffic) car.gameObject.SetActive(false);
            game.StartFreeDrive();
            while (game.Phase != CarCrashHudInput.RunPhase.Driving) yield return null;
            var player = game.vehicle.GetComponent<Rigidbody>();
            var chassis = player.GetComponent<BoxCollider>();
            var score = game.scoring;
            var police = game.Competition;

            if (SessionState.GetBool(Active + "Bursts", false))
            {
                foreach (var frame in CheckBursts(game, player)) yield return frame;
                yield break;
            }

            // Stage the driver on clear stretches of the same avenue. Contacts
            // must come from the physics simulation, never a scripted damage call.
            foreach (var probe in new[] { "Reverse impact", "Parking nudge", "Head-on impact" })
            {
                _stage = probe;
                bool nudge = probe == "Parking nudge", forward = probe == "Head-on impact";
                var start = new Vector3(forward ? 2.5f : .7f, .14f, forward ? 230f : nudge ? 135f : -225f);
                game.vehicle.RecoverAt(start, Quaternion.identity);
                var since = Time.time;
                while (Time.time - since < .6f) yield return null;
                foreach (var frame in Dispatch(game, !forward && !nudge)) yield return frame;
                since = Time.time;
                var firstStar = since;
                Check((player.position - start).sqrMagnitude < .25f && game.vehicle.SpeedKmh < 2f &&
                    police.TryGetPursuer(0, out var first) && Vector3.Distance(first, player.position) > 18f,
                    "Dispatch leaves the parked driver at rest and starts clear of the player");
                if (forward)
                {
                    for (int i = 0; i < 8; i++) score.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60);
                    foreach (var frame in AwaitLevel(police, player, 2, firstStar)) yield return frame;
                    var interceptor = GameObject.Find("Patrol 2");
                    Check(interceptor != null && interceptor.transform.position.z > player.position.z + 18f &&
                        interceptor.transform.forward.z < 0f, "Second star brings an oncoming interceptor");
                }
                var car = GameObject.Find(forward ? "Patrol 2" : "Patrol 1");
                var mover = car?.GetComponent<MovingTrafficObstacle>();
                var hull = car?.GetComponent<BoxCollider>();
                Check(mover != null && !mover.IsReleased && mover.Body.isKinematic &&
                    car.GetComponent<TrafficImpactTarget>()?.scoring == score &&
                    hull != null && hull.enabled && !hull.isTrigger && !Physics.GetIgnoreCollision(chassis, hull),
                    "Dispatched interceptor has a solid hull and participates in crash scoring");

                // Let the pursuing unit stop just short of the bumper for the slow tap.
                if (nudge)
                {
                    while (player.position.z - mover.Body.position.z > 5f && Time.time - since < 4f) yield return null;
                    Check(!mover.IsReleased && player.position.z - mover.Body.position.z <= 5.1f,
                        "Patrol closes on the parked driver without a crash");
                }
                int hits = score.Hits, damage = score.DamageRevision, points = score.Score;
                var lane = mover.Body.position.x;
                ExecuteEvents.Execute(GameObject.Find(forward ? "Accelerator pedal" : "Reverse pedal"),
                    new PointerEventData(EventSystem.current) { pointerId = 172 }, ExecuteEvents.pointerDownHandler);
                since = Time.time;
                while (!mover.IsReleased && Time.time - since < 4f) yield return null;
                game.Hud.ReleaseControls();
                Check(mover.IsReleased && !mover.Body.isKinematic && mover.Nudged == nudge,
                    $"Pedal contact transfers control to physics at {mover.Body.position}, driver at {player.position}");
                since = Time.time;
                int award = score.LastImpactScore;
                while (Time.time - since < .65f) yield return null;
                Check(hull.enabled && !hull.isTrigger && hull.gameObject.activeInHierarchy &&
                    !Physics.GetIgnoreCollision(chassis, hull), "Released patrol stays solid");
                if (!nudge)
                {
                    var side = Mathf.Abs(mover.Body.position.x - lane);
                    Check(side > .8f, $"Patrol slides aside by {side:F2} m");
                    Check(award > 0 && score.Hits == hits + 1 && score.Score == points + award &&
                        score.DamageRevision == damage + 1 && score.LastChainDepth == 0,
                        $"One direct impact awards {score.Score - points} points and causes {score.DamageRevision - damage} damage event(s)");
                }
                else
                {
                    Check(score.Score == points && score.Hits == hits && score.DamageRevision == damage,
                        "A gentle reverse tap moves the patrol without points or damage");
                    Check(police.WantedLevel == 1 && police.TryGetPursuer(0, out _) &&
                        police.EscapeProgress == 0f && police.BustProgress > 0f,
                        "An undamaged unit stays on the radar and keeps pinning the driver after a parking tap");
                    var priorCredits = police.EscapeCredits;
                    var arrests = police.Busts;
                    while (mover.Nudged && Time.time - since < 2f) yield return null;
                    Check(!mover.IsReleased && mover.Body.isKinematic && police.TryGetPursuer(0, out _) &&
                        Vector3.Distance(mover.Body.position, player.position) < 8f,
                        "After rolling free, the same car resumes pursuit at the contact site");
                    while (police.WantedLevel > 0 && Time.time - since < 5f) yield return null;
                    Check(police.WantedLevel == 0 && police.Busts == arrests + 1 && police.EscapeCredits == priorCredits,
                        "Staying parked after a nudge leads to arrest without an escape payout");
                    continue;
                }

                if (forward)
                {
                    _stage = "Pursuit levels";
                    Check(police.WantedLevel == 2 && !police.TryGetPursuer(1, out _),
                        "Disabling the interceptor clears its radar marker without adding a star");
                    // Place the driver clear of the wreck, still inside the tail's sight range.
                    game.vehicle.RecoverAt(new Vector3(2.5f, .14f, player.position.z + 28f), Quaternion.identity);
                    foreach (var frame in AwaitLevel(police, player, 3, firstStar)) yield return frame;
                    foreach (var frame in AwaitLevel(police, player, 4, firstStar)) yield return frame;
                    var block = GameObject.Find("Patrol 4").GetComponent<Rigidbody>();
                    Check(block.isKinematic && Mathf.Abs(block.transform.forward.x) > .7f,
                        "The fourth patrol holds a diagonal roadblock");
                    foreach (var frame in AwaitLevel(police, player, 5, firstStar)) yield return frame;
                    var armored = GameObject.Find("Patrol 5").GetComponent<Rigidbody>();
                    Check(police.PeakWanted == 5 && armored != null && armored.mass > 2000f,
                        "The chase peaks at level five with an armored SUV weighing over two tonnes");
                    var stars = GameObject.Find("Wanted stars")?.GetComponent<RacingHudGraphic>();
                    Check(stars != null && stars.value == 5 && police.TryGetPursuer(4, out _) && !police.TryGetPursuer(1, out _),
                        "All five stars light up and the radar excludes the disabled interceptor");
                    int credits = police.EscapeCredits;
                    foreach (var frame in CoolDown(game)) yield return frame;
                    _stage = "Coast road";
                    int busts = police.Busts;
                    game.vehicle.RecoverAt(new Vector3(296.7f, .14f, 548f), Quaternion.identity);
                    foreach (var frame in Dispatch(game)) yield return frame;
                    since = Time.time;
                    while (police.BustProgress < .1f && Time.time - since < 5f) yield return null;
                    Check(police.WantedLevel == 1 && police.BustProgress > 0 && police.EscapeProgress == 0 &&
                        GameObject.Find("Pursuit timer") != null, "A tail reaches the marina and warns a stationary driver");
                    since = Time.time;
                    while (police.WantedLevel > 0 && Time.time - since < 4f) yield return null;
                    Check(police.Busts == busts + 1 && police.WantedLevel == 0 && police.EscapeCredits == credits + 200,
                        "A live patrol can arrest a stopped driver without paying an escape reward");
                    continue;
                }
                // One disabled interceptor cannot keep pinning a stopped player.
                var escapes = police.Escapes;
                while (police.WantedLevel > 0 && Time.time - since < 6f) yield return null;
                Check(police.WantedLevel == 0 && police.Escapes == escapes + 1 && police.Busts == 0 &&
                    police.EscapeCredits == 80 * police.Escapes,
                    "A disabled patrol cannot bust the driver and the pursuit clears");
            }

            _stage = "Police-initiated ram";
            game.vehicle.RecoverAt(new Vector3(.7f, .14f, 90f), Quaternion.identity);
            foreach (var frame in Dispatch(game)) yield return frame;
            {
                var tail = GameObject.Find("Patrol 1").GetComponent<MovingTrafficObstacle>();
                var hull = tail.GetComponent<BoxCollider>();
                var hits = score.Hits;
                var damage = score.DamageRevision;
                var points = score.Score;
                var rams = police.RamContacts;
                var since = Time.time;
                // Give the driver one initial speed of 54 km/h. Coast without
                // touching the controls so only the tail can initiate a crash.
                player.linearVelocity = Vector3.forward * 15f;
                while (!police.RamThreat && Time.time - since < 6f) yield return null;
                var warning = Time.time;
                Check(police.RamThreat && police.RamContacts == rams && !tail.IsReleased,
                    "The driver receives a rear attack warning before contact");
                var effects = game.vehicle.GetComponent<VehicleImpactEffects>();
                var bursts = effects.TotalBursts;
                var speed = player.linearVelocity.z;
                var initialProgress = police.RamProgress;
                while (Time.time - warning < .35f) yield return null;
                var marker = GameObject.Find("Patrol charge lane")?.GetComponent<MeshRenderer>();
                Check(marker != null && marker.enabled && marker.GetComponent<MeshFilter>().sharedMesh.vertexCount > 0 &&
                    Vector3.Dot(marker.transform.forward, Vector3.forward) > .99f &&
                    Mathf.Abs(marker.transform.position.x - player.position.x) < .65f &&
                    police.RamProgress > initialProgress && police.RamProgress < 1f && tail.velocity.z > 5f,
                    "The rolling patrol marks its approach and builds charge before committing");
                var committed = false;
                while (police.RamContacts == rams && Time.time - since < 9f)
                {
                    committed |= police.RamThreat && police.RamProgress == 1f && marker.enabled;
                    speed = player.linearVelocity.z;
                    yield return null;
                }
                Check(committed, "The marked lane reaches full charge before the bumper strike");
                Check(police.RamContacts == rams + 1 && tail.Nudged && !tail.Body.isKinematic &&
                    Time.time - warning >= 1f && tail.Body.position.z < player.position.z &&
                    !Physics.GetIgnoreCollision(chassis, hull),
                    $"A moving patrol strikes from behind after {Time.time - since:F2} s (tail {tail.Body.position}, driver {player.position})");
                Check(effects.TotalBursts == bursts + 1 && player.linearVelocity.z > speed && tail.Body.linearVelocity.z > 0,
                    "The bumper strike pushes the driver forward, keeps the patrol rolling and produces one impact burst");
                since = Time.time;
                while (Time.time - since < .45f) yield return null;
                Check(!marker.enabled && !police.RamThreat && police.RamProgress == 0f,
                    "The lane and charge clear after contact");
                Check(score.DamageRevision == damage + 1 && score.Hits == hits && score.Score == points,
                    "A police ram deals one damage event without awarding points or hits");
                while (tail.Nudged && Time.time - since < 5f) yield return null;
                Check(!tail.IsReleased && tail.Body.isKinematic && police.TryGetPursuer(0, out _),
                    "The patrol rolls free and returns to pursuit after a ram");
                var escapes = police.Escapes;
                var creditsBeforeEscape = police.EscapeCredits;
                game.vehicle.RecoverAt(new Vector3(-230f, .18f, 560f), Quaternion.identity);
                since = Time.time;
                while (police.WantedLevel > 0 && Time.time - since < 6f) yield return null;
                Check(police.Escapes == escapes + 1 && police.WantedLevel == 0 && police.PeakWanted == 5 &&
                    police.EscapeCredits == creditsBeforeEscape + 80,
                    "A later one-star chase earns 80 credits without inheriting the previous five-star bonus");
            }

            // Change lanes during the telegraph. The tail must finish the run
            // along the original line instead of homing on the new lane.
            _stage = "Dodge";
            game.vehicle.RecoverAt(new Vector3(298.5f, .14f, 270f), Quaternion.identity);
            foreach (var frame in Dispatch(game)) yield return frame;
            {
                var since = Time.time;
                var damage = score.DamageRevision;
                var before = police.RamContacts;
                player.linearVelocity = Vector3.forward * 15f;
                while (!police.RamThreat && Time.time - since < 6f) yield return null;
                Check(police.RamThreat, "A new chase can announce a second attack");
                var warning = Time.time;
                while (Time.time - warning < .2f) yield return null;
                var marker = GameObject.Find("Patrol charge lane")?.GetComponent<MeshRenderer>();
                Check(marker != null && marker.enabled, "The next approach draws a fresh lane");
                var locked = marker.transform.position;
                var position = player.position;
                // Move to the adjacent lane at speed. RecoverAt would freeze
                // the wheels for 250 ms and cancel the ram as a stopped car.
                player.position = new Vector3(293.5f, position.y, position.z);
                player.rotation = Quaternion.identity;
                Physics.SyncTransforms();
                player.linearVelocity = Vector3.forward * 15f;
                since = Time.time;
                while (Time.time - since < .3f) yield return null;
                Check(police.RamThreat && marker.enabled && Mathf.Abs(marker.transform.position.x - locked.x) < .1f &&
                    marker.transform.position.z > locked.z + 1f && Mathf.Abs(locked.x - player.position.x) > 3f,
                    "The warning moves down the original lane after the driver dodges sideways");
                while (police.RamThreat && Time.time - since < 5f) yield return null;
                Check(!police.RamThreat && police.RamContacts == before && score.DamageRevision == damage &&
                    police.TryGetPursuer(0, out var miss) && Mathf.Abs(miss.x - player.position.x) > 2f,
                    "The patrol misses the driver in the adjacent lane");
                since = Time.time;
                while (Time.time - since < .3f) yield return null;
                Check(!marker.enabled && police.RamProgress == 0f && !police.RamThreat &&
                    police.TryGetPursuer(0, out var recovering) && Mathf.Abs(recovering.x - locked.x) < .2f &&
                    police.RamContacts == before && score.DamageRevision == damage,
                    "The patrol holds its line after a miss without clipping the new lane or rearming");
                game.vehicle.RecoverAt(new Vector3(-230f, .18f, 560f), Quaternion.identity);
                since = Time.time;
                while (police.WantedLevel > 0 && Time.time - since < 6f) yield return null;
                Check(police.WantedLevel == 0, "The driver can escape after dodging");
            }

            // These two points straddle the former off-road cutoff. Both are on
            // the same open stretch of coastal asphalt, within sight of the tail.
            foreach (var x in new[] { 284.5f, 283.8f })
            {
                _stage = $"Coastal shoulder x={x}";
                game.vehicle.RecoverAt(new Vector3(x, .14f, 150f), Quaternion.identity);
                var since = Time.time;
                while (Time.time - since < .5f) yield return null;
                var busts = police.Busts;
                var credits = police.EscapeCredits;
                foreach (var frame in Dispatch(game)) yield return frame;
                since = Time.time;
                while (police.BustProgress == 0f && Time.time - since < 5f) yield return null;
                Check(police.TryGetPursuer(0, out var tail) && Vector3.Distance(player.position, tail) < 8f &&
                    police.BustProgress > 0f && police.EscapeProgress == 0f,
                    "The patrol closes to arrest range on the shoulder");
                while (police.WantedLevel > 0 && Time.time - since < 8f) yield return null;
                Check(police.WantedLevel == 0 && police.Busts == busts + 1 && police.EscapeCredits == credits,
                    "A parked driver neither stalls the chase nor receives an escape payout");
            }

            _stage = "Breaking line of sight";
            var cover = new GameObject("QA solid wall", typeof(BoxCollider));
            cover.transform.position = new Vector3(.7f, 2f, -230f);
            cover.GetComponent<BoxCollider>().size = new Vector3(16f, 4f, .5f);
            game.vehicle.RecoverAt(new Vector3(.7f, .14f, -225f), Quaternion.identity);
            Physics.SyncTransforms();
            var priorEscapes = police.Escapes;
            foreach (var frame in Dispatch(game)) yield return frame;
            var started = Time.time;
            while (Time.time - started < 3f) yield return null;
            Check(police.TryGetPursuer(0, out var behindWall) && behindWall.z < -230f &&
                police.EscapeProgress > .4f && police.BustProgress == 0f && police.NextStarProgress == 0f,
                "A solid wall blocks pursuit, sight and star progression");
            while (police.WantedLevel > 0 && Time.time - started < 6f) yield return null;
            Check(police.Escapes == priorEscapes + 1 && Time.time - started >= 4.8f,
                "Remaining concealed for five seconds clears the chase");
            Object.Destroy(cover);

            // Recycle the entire city pool on the same physics tick. Cars may wait
            // for a clear slot but cannot teleport onto the player or each other.
            foreach (var edge in new[] { new Vector3(2.3f, .14f, -384f), new Vector3(-2.3f, .14f, 622f) })
            {
                _stage = $"Traffic boundary z={edge.z}";
                game.vehicle.RecoverAt(edge, Quaternion.identity);
                started = Time.time;
                while (Time.time - started < .6f) yield return null;
                var hits = score.Hits;
                var points = score.Score;
                var damage = score.DamageRevision;
                foreach (var car in traffic)
                {
                    car.gameObject.SetActive(true);
                    car.ResetTraffic();
                }
                Physics.SyncTransforms();
                started = Time.time;
                while (Time.time - started < .2f) yield return null;
                var nearest = float.MaxValue;
                var gap = float.MaxValue;
                int returned = 0;
                for (int i = 0; i < traffic.Length; i++)
                {
                    var position = traffic[i].Body.position;
                    nearest = Mathf.Min(nearest, Vector3.Distance(position, player.position));
                    if (Mathf.Abs(position.z - edge.z) < 165f) returned++;
                    for (int j = 0; j < i; j++)
                    {
                        var delta = traffic[j].Body.position - position;
                        if (Mathf.Abs(delta.x) < 2.8f) gap = Mathf.Min(gap, Mathf.Abs(delta.z));
                    }
                }
                Check(returned > 0 && nearest > 30f, $"Traffic returns clear of the driver ({nearest:F1} m)");
                Check(gap > 7f, $"Simultaneous lane returns keep a safe gap ({gap:F1} m)");
                while (Time.time - started < 4f) yield return null;
                Check(Vector3.Distance(player.position, edge) < .5f && score.Hits == hits && score.Score == points &&
                    score.DamageRevision == damage && police.WantedLevel == 0,
                    "Waiting at the map edge gives no impulse, free points, damage or wanted level");
                foreach (var car in traffic) car.gameObject.SetActive(false);
            }
        }
    }
}
