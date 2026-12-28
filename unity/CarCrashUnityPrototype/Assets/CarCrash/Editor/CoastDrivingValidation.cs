using System;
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
    // Run in a dedicated editor process with -batchmode -executeMethod
    // CarCrashEditor.CoastDrivingValidation.Validate (without -quit).
    [InitializeOnLoad]
    public static partial class CoastDrivingValidation
    {
        private const string Active = "CarCrash.CoastDrivingQA";
        private const string Folder = "Builds/Validation/";
        private static readonly string[] Keys = { CarCrashHudInput.DrivingDemoSeenKey, "CarCrash.ExploredPlaces",
            "CarCrash.BestImpactScore", "CarCrash.CoastalRain", "CarCrash.Vehicle" };
        private static readonly List<string> Passed = new();
        private static readonly List<string> Failed = new();
        private static CarCrashHudInput _game;
        private static double _deadline;
        private static int _step;
        private static float _since, _peak;
        private static Vector3 _patrolStart;
        private static TrafficImpactTarget _lead;
        private static Rigidbody _scrap;
        private static Vector3 _origin, _forward;
        private static int _startHits, _startDamage, _chainDamage;
        private static float _lateral;
        private static bool _turned, _passStaged, _overlapChecked;
        private static int _sceneHandle;

        [Serializable] private sealed class Report
        {
            public bool passed;
            public float distance, height, wetness, rivalTravel;
            public int tricks, wanted, escapes, points;
            public string[] checks, failures;
        }
        private static readonly Report Result = new();

        static CoastDrivingValidation()
        {
            if (SessionState.GetBool(Active, false)) Attach();
        }

        public static void Validate()
        {
            if (!Application.isBatchMode)
                throw new InvalidOperationException("Run driving QA in a separate batch editor so the open scene is untouched.");
            Directory.CreateDirectory(Folder);
            EditorSceneManager.OpenScene("Assets/CarCrash/Scenes/ImpactRunPrototype.unity");
            foreach (var key in Keys)
                SessionState.SetInt(Active + key, PlayerPrefs.GetInt(key, -1));
            SessionState.SetFloat(Active + "Sound", AudioListener.volume);
            PlayerPrefs.SetInt(CarCrashHudInput.DrivingDemoSeenKey, 1);
            PlayerPrefs.SetInt("CarCrash.Vehicle", 0);
            SessionState.SetBool(Active, true);
            Attach();
            EditorApplication.isPlaying = true;
        }

        private static void Attach()
        {
            _deadline = EditorApplication.timeSinceStartup + 180;
            EditorApplication.update -= Tick;
            EditorApplication.update += Tick;
        }

        private static bool FindSession()
        {
            _game = Object.FindFirstObjectByType<CarCrashHudInput>();
            if (_game == null || _game.Hud == null || _game.gameObject.scene.handle == _sceneHandle) return false;
            _sceneHandle = _game.gameObject.scene.handle;
            AudioListener.volume = 0;
            _game.SendMessage("OnApplicationFocus", true);
            // Repeatable physics on the actual ramp, independent of traffic signal timing.
            foreach (var car in Object.FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None))
            {
                if (car.name == "Traffic_Pearl_GT") _prototype = car;
                car.gameObject.SetActive(false);
            }
            return true;
        }

        private static void Check(bool condition, string message)
        {
            (condition ? Passed : Failed).Add(message);
            Debug.Log("[Coast QA] " + (condition ? "PASS " : "FAIL ") + message);
        }

        private static void Capture(string frame)
        {
            if (SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            var camera = _game.CameraRig.GetComponent<Camera>();
            var target = camera.targetTexture;
            var active = RenderTexture.active;
            var aspect = camera.aspect;
            var image = new Texture2D(960, 540, TextureFormat.RGB24, false);
            var render = RenderTexture.GetTemporary(960, 540, 24);
            try
            {
                camera.aspect = 960f / 540;
                camera.targetTexture = render;
                camera.Render();
                RenderTexture.active = render;
                image.ReadPixels(new Rect(0, 0, 960, 540), 0, 0);
                image.Apply();
                File.WriteAllBytes(Folder + "coast-" + frame + ".png", image.EncodeToPNG());
            }
            finally
            {
                camera.targetTexture = target;
                camera.aspect = aspect;
                RenderTexture.active = active;
                RenderTexture.ReleaseTemporary(render);
                Object.Destroy(image);
            }
        }

        private static TrafficImpactTarget StoppedCar(float z)
        {
            var car = new GameObject("QA stopped sedan", typeof(BoxCollider), typeof(Rigidbody));
            car.transform.position = new Vector3(2.3f, .63f, z);
            car.GetComponent<BoxCollider>().size = new Vector3(1.86f, 1.2f, 4.1f);
            car.GetComponent<Rigidbody>().mass = 1510;
            var mover = car.AddComponent<MovingTrafficObstacle>();
            mover.velocity = Vector3.zero;
            mover.observer = _game.vehicle.transform;
            var traffic = car.AddComponent<TrafficImpactTarget>();
            traffic.scoring = _game.scoring;
            return traffic;
        }

        private static void Tick()
        {
            try
            {
                if (EditorApplication.timeSinceStartup > _deadline) throw new TimeoutException("Stage " + _step);
                if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
                if (_step >= 16)
                {
                    TickTraffic();
                    return;
                }
                switch (_step)
                {
                    case 0:
                        if (!FindSession()) return;
                        CoastalDrive.SetRainEnabled(true);
                        _game.StartFreeDrive();
                        _step++;
                        break;
                    case 1:
                        if (_game.Phase != CarCrashHudInput.RunPhase.Driving || _game.ElapsedSeconds < .5f) return;
                        Check(GameObject.Find("Old Town launch") != null && GameObject.Find("Apex entrance jump") != null &&
                            GameObject.Find("Apex return jump") != null, "Free Drive includes three stunt decks");
                        Capture("ramp");
                        var pedal = GameObject.Find("Accelerator pedal");
                        ExecuteEvents.Execute(pedal, new PointerEventData(EventSystem.current) { pointerId = 101 },
                            ExecuteEvents.pointerDownHandler);
                        Check(_game.Hud.GasHeld, "Accelerator accepts the touch");
                        _step++;
                        break;
                    case 2:
                        var player = _game.vehicle.transform;
                        _peak = Mathf.Max(_peak, player.position.y);
                        if (!_game.Coast.Airborne && _game.ElapsedSeconds < 7f) return;
                        Check(_game.Coast.Airborne, $"Straight acceleration launches the car at {player.position}");
                        if (_game.Coast.Airborne) _game.ActivateBoost();
                        _since = Time.time;
                        _step++;
                        break;
                    case 3:
                        _peak = Mathf.Max(_peak, _game.vehicle.transform.position.y);
                        if (_game.vehicle.transform.forward.z < -.35f && !_turned)
                        {
                            _turned = true;
                            Capture("spin");
                        }
                        if (_game.Coast.Airborne && Time.time - _since < 4f) return;
                        _game.Hud.ReleaseControls();
                        Result.distance = _game.Coast.LongestJump;
                        Result.tricks = _game.Coast.Tricks;
                        Result.height = _peak;
                        Result.points = _game.Coast.StuntPoints;
                        Check(_peak > 2.5f && _turned, $"Rigidbody spins above the road, peak {_peak:F1} m");
                        Check(Result.distance > 10 && Result.tricks == 1 && _game.Coast.Landings == 1 &&
                            Result.points == _game.scoring.Score && Result.points > 450, "One clean spin banks one landing and its points");
                        Check(!_game.vehicle.StuntFlight && _game.CameraRig.target == _game.vehicle.transform,
                            "Driving assists and camera target restored");
                        var rain = Shader.GetGlobalVector("_ElysianRain");
                        Result.wetness = rain.x;
                        var drops = GameObject.Find("Wind-driven rain")?.GetComponent<ParticleSystem>();
                        Check(rain.x > .6f && rain.y > .25f && drops != null && drops.emission.rateOverTime.constant > 100,
                            "Rain emitter runs and wets the road shader");
                        Capture("rain");
                        _since = Time.time;
                        _step++;
                        break;
                    case 4:
                        if (Time.time - _since < .5f) return;
                        CoastalDrive.SetRainEnabled(false);
                        for (var i = 0; i < 5; i++) _game.scoring.RegisterCityPropBreak(VehicleImpactSurface.Metal, 60);
                        _since = Time.time;
                        _step++;
                        break;
                    case 5:
                        if (Time.time - _since < StreetCompetition.AlertSeconds - .1f) return;
                        if (_game.Competition.WantedLevel == 0 && Time.time - _since < StreetCompetition.AlertSeconds + 1f) return;
                        Result.wanted = _game.Competition.WantedLevel;
                        var patrol = GameObject.Find("Patrol 1");
                        Check(Result.wanted == 1 && patrol != null && GameObject.Find("Patrol 2") == null,
                            "Five rapid smashes start one pursuit after the dispatch delay");
                        if (patrol != null) _patrolStart = patrol.transform.position;
                        _since = Time.time;
                        _step++;
                        break;
                    case 6:
                        if (Time.time - _since < 1.3f) return;
                        var chasing = GameObject.Find("Patrol 1");
                        Check(chasing != null && Vector3.Distance(_patrolStart, chasing.transform.position) > 3,
                            "Patrol moves toward the player");
                        // Put the player on the motor park infield to test the full escape timer.
                        _game.vehicle.RecoverAt(new Vector3(-230, .18f, 560), Quaternion.identity);
                        _since = Time.time;
                        _step++;
                        break;
                    case 7:
                        if (Time.time - _since < 6f) return;
                        Result.escapes = _game.Competition.Escapes;
                        Check(Result.escapes == 1 && _game.Competition.WantedLevel == 0 && GameObject.Find("Patrol 1") == null,
                            "Open ground breaks pursuit and clears the wanted level");
                        Check(Shader.GetGlobalVector("_ElysianRain").x == 0 && GameObject.Find("Wind-driven rain") == null,
                            "Clearing weather deactivates particles and dries the road");
                        _game.Hud.ReleaseControls();
                        _game.vehicle.RecoverAt(new Vector3(2.3f,.14f,-190f),Quaternion.identity);
                        _startHits = _game.scoring.Hits;
                        _startDamage = _game.scoring.DamageRevision;
                        _since = Time.time;
                        _step = 11;
                        break;
                    case 11:
                        if (Time.time - _since < .55f) return;
                        _lead = StoppedCar(-178);
                        StoppedCar(-173.35f);
                        Physics.SyncTransforms();
                        _game.vehicle.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * 23;
                        ExecuteEvents.Execute(GameObject.Find("Accelerator pedal"),
                            new PointerEventData(EventSystem.current) {pointerId=144},ExecuteEvents.pointerDownHandler);
                        _since = Time.time;
                        _lateral = 0f;
                        _chainDamage = -1;
                        _step = 12;
                        break;
                    case 12:
                        // Sample at the chain itself. The car covers another 100 m
                        // under throttle and may subsequently hit scenery.
                        if (_chainDamage < 0 && _game.scoring.PeakChainDepth >= 1)
                            _chainDamage = _game.scoring.DamageRevision - _startDamage;
                        if (_lead != null && _lead.IsReleased)
                            _lateral = Mathf.Max(_lateral,Mathf.Abs(_lead.transform.position.x-2.3f));
                        if (Time.time - _since < 4.6f) return;
                        Check(_game.scoring.Hits >= _startHits + 2 && _game.scoring.PeakChainDepth >= 1,
                            "Rear-end collision still awards a chain impact");
                        Check(_chainDamage == 1, $"The two-car chain causes one direct damage event ({_chainDamage})");
                        Check(_game.scoring.DamageRevision == _startDamage + 1 &&
                            Mathf.Abs(_game.vehicle.transform.position.x - 2.3f) < 2.4f,
                            $"Holding straight after a pileup avoids a second crash, final position {_game.vehicle.transform.position}");
                        Check(_lateral > 2.1f,
                            $"Struck sedan clears the lane, max lateral movement {_lateral:F1} m");
                        Check(_game.vehicle.transform.position.z > -168f,
                            $"Held gas clears both wrecks without recovery, z={_game.vehicle.transform.position.z:F1}");
                        _game.ReturnHome();
                        _step = 16;
                        break;
                    case 13:
                        if (!FindSession()) return;
                        _game.StartImpactRun();
                        _game.BeginRun();
                        _step++;
                        break;
                    case 14:
                        if (_game.Phase != CarCrashHudInput.RunPhase.Driving || _game.ElapsedSeconds < .5f) return;
                        // Put the real staged wreck on the starting straight for a repeatable impact.
                        foreach (var item in Object.FindObjectsByType<ImpactCourseTarget>(FindObjectsSortMode.None))
                        {
                            if (item.name.EndsWith(ImpactTargetSpec.HitLabels[(int)ImpactTargetKind.Wreck]))
                                _scrap = item.GetComponent<Rigidbody>();
                            else item.gameObject.SetActive(false);
                        }
                        var body = _game.Mission.VehicleBody;
                        _origin = body.position;
                        _forward = Vector3.ProjectOnPlane(body.transform.forward, Vector3.up).normalized;
                        var start = _origin + _forward * 12;
                        start.y = .04f;
                        _scrap.position = start;
                        _scrap.rotation = Quaternion.LookRotation(_forward);
                        _scrap.linearVelocity = _scrap.angularVelocity = Vector3.zero;
                        Physics.SyncTransforms();
                        body.linearVelocity = _forward * 23;
                        ExecuteEvents.Execute(GameObject.Find("Accelerator pedal"),
                            new PointerEventData(EventSystem.current) {pointerId=145},ExecuteEvents.pointerDownHandler);
                        _since = Time.time;
                        _step++;
                        break;
                    case 15:
                        if (Time.time - _since < 2.1f) return;
                        var side = Mathf.Abs(Vector3.Dot(_scrap.position - _origin, Vector3.Cross(Vector3.up, _forward)));
                        Check(_game.Mission.HitsOf(ImpactTargetKind.Wreck) == 1 &&
                            _game.Mission.Score == ImpactTargetSpec.Points[(int)ImpactTargetKind.Wreck],
                            "Impact Run credits one scrap car exactly once");
                        Check(side > 2f && Vector3.Dot(_game.Mission.VehicleBody.position - _origin, _forward) > 18,
                            $"Impact Run scrap car moves aside by {side:F1} m and the driver continues");
                        Check(!Physics.GetIgnoreCollision(_scrap.GetComponent<Collider>(), _game.vehicle.GetComponent<BoxCollider>()),
                            "Impact Run wreck stays solid after scoring");
                        _game.ReturnHome();
                        _step = 8;
                        break;
                    case 8:
                        if (!FindSession()) return;
                        _game.StartTimeTrial();
                        _game.BeginRun();
                        _step++;
                        break;
                    case 9:
                        if (_game.Phase != CarCrashHudInput.RunPhase.Driving || _game.ElapsedSeconds < 3f) return;
                        var race = _game.Competition;
                        Check(GameObject.Find("Old Town launch") == null, "Race route excludes Free Drive ramps");
                        Result.rivalTravel = race.RivalDistance(0);
                        Check(race.FieldSize == 4 && Result.rivalTravel > 10 && race.RivalDistance(1) > 8 &&
                            race.RivalDistance(2) > 5 && race.Position == 4, "Three AI rivals move ahead of the parked player");
                        int leaders = 0, rivals = 0;
                        for (int i = 0; i < 3; ++i)
                            if (race.TryGetRival(i, out var target, out var leader) && target != null)
                            {
                                rivals++;
                                if (leader) leaders++;
                            }
                        Check(rivals == 3 && leaders == 1, "Three trackable opponents and one race leader");
                        CheckRivalMarkers("Live city minimap");
                        _game.ToggleMap();
                        CheckRivalMarkers("Course live route");
                        _game.CloseMap();
                        Capture("rivals");
                        // Let the race clock account for GPU readback and PNG
                        // encoding before positioning the player for the pass.
                        _since = _game.ElapsedSeconds;
                        _step++;
                        break;
                    case 10:
                        if (_game.ElapsedSeconds <= _since) return;
                        if (!_passStaged)
                        {
                            var lead = GameObject.Find("Rival Jax").transform;
                            Check(lead.TryGetComponent<RivalGhost>(out var ghost) && !ghost.Active,
                                "Rivals look solid when their racing lines are clear");
                            // Stage a close pass on the first straight. Use the
                            // same unscaled race clock as StreetCompetition.Race.
                            _game.vehicle.RecoverAt(lead.position + lead.forward * 2f + lead.right * 1.1f + Vector3.up * .1f, lead.rotation);
                            _since = _game.ElapsedSeconds;
                            _passStaged = true;
                            return;
                        }
                        if (_game.ElapsedSeconds - _since < .12f) return;
                        if (!_overlapChecked)
                        {
                            var passing = GameObject.Find("Rival Jax").GetComponent<RivalGhost>();
                            Check(passing.Active && UsesGhostShader(passing),
                                "A close pass uses the non-contact ghost shader");
                            Capture("close-pass");
                            _overlapChecked = true;
                        }
                        if (_game.ElapsedSeconds - _since < .7f) return;
                        var clear = GameObject.Find("Rival Jax").GetComponent<RivalGhost>();
                        Check(!clear.Active && !UsesGhostShader(clear) && _game.scoring.Hits == 0,
                            "After an overtake the rival restores its original materials without scoring a crash");
                        Complete();
                        break;
                }
            }
            catch (Exception error)
            {
                Failed.Add($"Stage {_step} / {error}");
                Complete();
            }
        }

        private static void CheckRivalMarkers(string name)
        {
            var graphic = GameObject.Find(name)?.GetComponent<RacingHudGraphic>();
            Check(graphic != null && graphic.competition == _game.Competition, name + " tracks the live race");
            if (graphic == null || SystemInfo.graphicsDeviceType == UnityEngine.Rendering.GraphicsDeviceType.Null) return;
            Canvas.ForceUpdateCanvases();
            var mesh = graphic.canvasRenderer.GetMesh();
            if (mesh == null) { Check(false, name + " has a rendered mesh"); return; }
            // Each livery contributes a colored arrow. Check actual UI vertices,
            // so missing markers or three arrows drawn on top of each other fail.
            var colors = mesh.colors32;
            var vertices = mesh.vertices;
            var centers = new Vector2[3];
            var counts = new int[3];
            for (int i = 0; i < colors.Length; )
            {
                // Ignore larger same-colored runs such as the amber finish disc.
                int first = i;
                var c = colors[i++];
                while (i < colors.Length && colors[i].Equals(c)) i++;
                if (i - first != 3) continue;
                int slot = c.b > 230 && c.r < 100 ? 1 :
                    c.r > 220 && c.b < 135 ? (c.g < 135 ? 0 : 2) : -1;
                if (slot < 0) continue;
                centers[slot] = (Vector2)(vertices[first] + vertices[first+1] + vertices[first+2]) / 3f;
                counts[slot]++;
            }
            Check(Array.TrueForAll(counts, count => count == 1) &&
                Vector2.Distance(centers[0], centers[1]) > 9f && Vector2.Distance(centers[0], centers[2]) > 9f &&
                Vector2.Distance(centers[1], centers[2]) > 9f,
                name + " renders all three separate rival arrows (" + string.Join(",",counts) + ")");
        }

        private static bool UsesGhostShader(RivalGhost car)
        {
            foreach (var renderer in car.GetComponentsInChildren<Renderer>())
                foreach (var material in renderer.sharedMaterials)
                    if (material != null && material.shader.name == "CarCrash/RivalGhost") return true;
            return false;
        }

        private static void Complete()
        {
            EditorApplication.update -= Tick;
            SessionState.SetBool(Active, false);
            AudioListener.volume = SessionState.GetFloat(Active + "Sound", 1);
            foreach (var key in Keys)
            {
                var old = SessionState.GetInt(Active + key, -1);
                if (old >= 0) PlayerPrefs.SetInt(key, old);
                else PlayerPrefs.DeleteKey(key);
                SessionState.EraseInt(Active + key);
            }
            PlayerPrefs.Save();
            Result.passed = Failed.Count == 0;
            Result.checks = Passed.ToArray();
            Result.failures = Failed.ToArray();
            File.WriteAllText(Folder + "coast-driving-qa.json", JsonUtility.ToJson(Result, true));
            Debug.Log("COAST_DRIVING_QA_" + (Result.passed ? "PASS " : "FAIL ") + JsonUtility.ToJson(Result));
            EditorApplication.Exit(Result.passed ? 0 : 1);
        }
    }
}
