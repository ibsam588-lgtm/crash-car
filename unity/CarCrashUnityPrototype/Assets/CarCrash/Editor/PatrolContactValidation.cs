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

        public static void Validate()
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
            SessionState.SetBool(Active, true);
            Attach();
            EditorApplication.isPlaying = true;
        }

        private static void Attach()
        {
            _deadline = EditorApplication.timeSinceStartup + 210;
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
            var result = new Report { passed = failure == null, checks = Checks.ToArray(), failure = failure };
            File.WriteAllText("Builds/Validation/patrol-contact-qa.json", JsonUtility.ToJson(result, true));
            Debug.Log("PATROL_CONTACT_QA_" + (result.passed ? "PASS " : "FAIL ") + JsonUtility.ToJson(result));
            EditorApplication.Exit(result.passed ? 0 : 1);
        }

        private static void Check(bool success, string check)
        {
            if (!success) throw new InvalidOperationException(check);
            Checks.Add(_stage + " / " + check);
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

            // Use separate clear stretches of the same avenue. Only the dispatch
            // conditions are seeded. Contacts must come from the physics simulation.
            foreach (var probe in new[] { "Reverse impact", "Parking nudge", "Head-on impact" })
            {
                _stage = probe;
                bool nudge = probe == "Parking nudge", forward = probe == "Head-on impact";
                var start = new Vector3(forward ? 2.5f : .7f, .14f, forward ? 320f : nudge ? 135f : -225f);
                game.vehicle.RecoverAt(start, Quaternion.identity);
                var since = Time.time;
                while (Time.time - since < .6f) yield return null;
                int chaseStart = score.Hits;
                for (int i = 0; i < (forward ? 3 : 1); i++) score.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60);
                since = Time.time;
                while (police.WantedLevel == 0 && Time.time - since < 1f) yield return null;
                if (forward)
                {
                    var interceptor = GameObject.Find("Patrol 2");
                    Check(police.WantedLevel == 2 && interceptor != null && interceptor.transform.position.z > player.position.z &&
                        GameObject.Find("Patrol 3") == null, "Three hits bring an oncoming interceptor at level two");
                    for (int i = 0; i < 2; i++) score.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60);
                    since = Time.time;
                    while (Time.time - since < .12f) yield return null;
                    Check(police.WantedLevel == 3 && GameObject.Find("Patrol 3") != null &&
                        GameObject.Find("Patrol 4") == null, "Five hits add a flank car at level three");
                }
                else Check(police.WantedLevel == 1 && GameObject.Find("Patrol 2") == null, "One hit dispatches one patrol");
                var car = GameObject.Find(forward ? "Patrol 2" : "Patrol 1");
                var mover = car?.GetComponent<MovingTrafficObstacle>();
                var hull = car?.GetComponent<BoxCollider>();
                Check((player.position - start).sqrMagnitude < .25f && game.vehicle.SpeedKmh < 2f &&
                    mover != null && Vector3.Distance(mover.Body.position, player.position) > 18f,
                    "Dispatch leaves the parked driver at rest and starts clear of the player");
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
                    // The head-on impact itself was the sixth hit. Move clear of the wreck
                    // and keep the same chase active for the final two reinforcements.
                    _stage = "Pursuit levels";
                    Check(score.Hits - chaseStart == 6 && police.WantedLevel == 3, "Six hits keep the chase at level three");
                    game.vehicle.RecoverAt(new Vector3(2.5f, .14f, 455f), Quaternion.identity);
                    for (int hit = 7; hit <= 9; hit++)
                    {
                        score.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60);
                        since = Time.time;
                        while (Time.time - since < .15f) yield return null;
                        int expected = hit == 9 ? 5 : 4;
                        Check(score.Hits - chaseStart == hit && police.WantedLevel == expected &&
                            GameObject.Find("Patrol 4") != null && (GameObject.Find("Patrol 5") != null) == (expected == 5),
                            $"Hit {hit} yields wanted level {expected} and dispatches through Patrol {expected}");
                    }
                    var armored = GameObject.Find("Patrol 5").GetComponent<Rigidbody>();
                    Check(police.PeakWanted == 5 && armored != null && armored.mass > 2000f,
                        "The chase peaks at level five with an armored SUV weighing over two tonnes");
                    var stars = GameObject.Find("Wanted stars")?.GetComponent<RacingHudGraphic>();
                    Check(stars != null && stars.value == 5 && police.TryGetPursuer(4, out _) && !police.TryGetPursuer(1, out _),
                        "All five stars light up and the radar excludes the disabled interceptor");
                    var block = GameObject.Find("Patrol 4").GetComponent<Rigidbody>();
                    Check(block.isKinematic && Mathf.Abs(block.transform.forward.x) > .7f,
                        "The fourth patrol holds a diagonal roadblock");
                    int credits = police.EscapeCredits;
                    game.vehicle.RecoverAt(new Vector3(-230f, .18f, 560f), Quaternion.identity);
                    since = Time.time;
                    while (police.WantedLevel > 0 && Time.time - since < 6f) yield return null;
                    Check(police.WantedLevel == 0 && police.EscapeCredits == credits + 200 &&
                        Time.time - since >= 4.8f, "Five-star escape takes five seconds and earns 200 credits");
                    _stage = "Coast road";
                    int busts = police.Busts;
                    game.vehicle.RecoverAt(new Vector3(296.7f, .14f, 548f), Quaternion.identity);
                    score.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60);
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
                score.RegisterCityPropBreak(VehicleImpactSurface.Wood, 55f);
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
            score.RegisterCityPropBreak(VehicleImpactSurface.Wood, 55f);
            var started = Time.time;
            while (Time.time - started < 3f) yield return null;
            Check(police.TryGetPursuer(0, out var behindWall) && behindWall.z < -230f &&
                police.EscapeProgress > .4f && police.BustProgress == 0f,
                "A solid wall blocks both pursuit and sight");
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
