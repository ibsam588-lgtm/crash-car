using System;
using System.Collections.Generic;
using System.IO;
using CarCrash;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Object = UnityEngine.Object;

namespace CarCrashEditor
{
    [InitializeOnLoad]
    public static class CarCrashFleetValidation
    {
        private const string ActiveKey="CarCrash.FleetQa.Active";
        private static CarCrashHudInput _session;
        private static int _stage,_index,_oldVehicle;
        private static bool _hadVehicle;
        private static double _next,_deadline,_reverseDeadline;
        private static Vector3 _start;
        private static float _heading;
        private static string _runtimeError;
        private static int _particlesAtPause;
        private static TrafficImpactTarget _trafficTarget;
        private static double _trafficDeadline;
        private static float _coupeImpactSpeed;
        private static readonly List<string> Checks=new();
        private static readonly List<string> Failures=new();
        private static readonly List<DriveResult> Drives=new();
        private static readonly Dictionary<string, (bool had, int value)> TuningPreferences = new();
        private static DriveResult _drive;
        [Serializable] private class DriveResult { public string vehicle; public int grounded; public float forwardMetres,reverseMetres,reverseHeading; }
        [Serializable] private class Report { public bool passed; public string[] checks,failures; public DriveResult[] drives; }

        static CarCrashFleetValidation() { if(SessionState.GetBool(ActiveKey,false)) Attach(); }
        [MenuItem("Car Crash/Validate Garage Fleet and Crash Effects")]
        public static void Validate()
        {
            EditorSceneManager.OpenScene("Assets/CarCrash/Scenes/ImpactRunPrototype.unity");
            SessionState.SetBool(ActiveKey,true); Attach(); EditorApplication.isPlaying=true;
        }
        private static void Attach()
        {
            _stage=0; _index=0; _next=0; _deadline=EditorApplication.timeSinceStartup+180;
            Checks.Clear(); Failures.Clear(); Drives.Clear(); _runtimeError=null;
            TuningPreferences.Clear();
            EditorApplication.update-=Tick; EditorApplication.update+=Tick;
            Application.logMessageReceived-=OnLog; Application.logMessageReceived+=OnLog;
        }
        private static void OnLog(string message,string stack,LogType type)
        { if(type is LogType.Exception or LogType.Error or LogType.Assert) _runtimeError=message; }
        private static void Tick()
        {
            try
            {
                if(_runtimeError!=null) throw new Exception(_runtimeError);
                if(EditorApplication.timeSinceStartup>_deadline) throw new TimeoutException("Fleet QA stage "+_stage);
                if(!EditorApplication.isPlaying || EditorApplication.isCompiling)return;
                // Sample acceleration and braking after simulated steps, even on a busy build host.
                var now = (_stage >= 2 && _stage <= 9) || _stage == 20 || _stage == 21
                    ? Time.fixedTimeAsDouble : EditorApplication.timeSinceStartup;
                if(now < _next)return;
                switch(_stage)
                {
                    case 0:
                        _session=Object.FindFirstObjectByType<CarCrashHudInput>();
                        if(_session==null || _session.Hud==null)return;
                        _hadVehicle=PlayerPrefs.HasKey("CarCrash.Vehicle"); _oldVehicle=PlayerPrefs.GetInt("CarCrash.Vehicle");
                        var rides = _session.Garage.vehicles;
                        Check(Array.FindAll(rides, ride => !ride.premium).Length == 7 &&
                            Array.FindAll(rides, ride => ride.premium).Length >= 5,
                            "The garage includes seven fleet vehicles and at least five premium models");
                        _session.OpenGarage();
                        _session.SelectVehicle(0);
                        foreach(var spec in rides)
                        {
                            var button=GameObject.Find("Select vehicle "+spec.id)?.GetComponent<Button>();
                            if (button == null)
                            {
                                GameObject.Find(spec.premium ? "Garage premium tab" : "Garage fleet tab")?.GetComponent<Button>().onClick.Invoke();
                                button=GameObject.Find("Select vehicle "+spec.id)?.GetComponent<Button>();
                            }
                            Check(button!=null,"A working garage card exists for "+spec.displayName);
                            if(button==null)continue;
                            var portrait = button.GetComponentInChildren<RawImage>();
                            Check(portrait != null && portrait.enabled && portrait.texture != null &&
                                portrait.texture.name == spec.id && !portrait.raycastTarget,
                                "Garage card shows the correct model portrait for " + spec.id);
                            button.onClick.Invoke();
                            Check(_session.Garage.Current==spec && Mathf.Abs(_session.vehicle.GetComponent<Rigidbody>().mass-spec.mass)<1f,
                                "The card selects the actual vehicle and its handling: "+spec.id);
                            var wheels=_session.vehicle.GetComponentsInChildren<WheelCollider>();
                            Check(wheels.Length==4 && _session.vehicle.frontLeftVisual!=null && _session.vehicle.rearRightVisual!=null,
                                "All four physical wheels bind to the selected model: "+spec.id);
                            _session.vehicle.SendMessage("LateUpdate");
                            var hubs = new[] { _session.vehicle.frontLeftVisual, _session.vehicle.frontRightVisual,
                                _session.vehicle.rearLeftVisual, _session.vehicle.rearRightVisual };
                            for (var i = 0; i < hubs.Length; i++)
                                Check(Vector3.Distance(_session.vehicle.transform.InverseTransformPoint(hubs[i].position),
                                    spec.wheelCenters[i]) < .002f, $"Showroom wheel {i} sits at the model hub for {spec.id}");
                        }
                        CheckEditionHardware("police", "Patrol lightbar plinth");
                        CheckEditionHardware("velocity", "Velocity RS carbon aerofoil");
                        CheckEditionHardware("bulwark", "Bulwark upper brush guard");
                        CheckEditionHardware("solstice", "Integrated fastback deck lip");
                        CheckEditionHardware("switchback", "Rally roof scoop");
                        CheckEditionHardware("undertow", "Full-width front luminous belt");
                        CheckEditionHardware("monarch", "Shooting brake liftgate spoiler");
                        CheckGarageUpgrades();
                        _session.SelectVehicle(0);
                        foreach(var traffic in Object.FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None))traffic.gameObject.SetActive(false);
                        foreach(var person in Object.FindObjectsByType<CityPedestrian>(FindObjectsSortMode.None))person.gameObject.SetActive(false);
                        foreach(var collider in Object.FindFirstObjectByType<CityRoadNetwork>().GetComponentsInChildren<Collider>())
                            if(collider.bounds.size.y>.3f)collider.enabled=false;
                        _session.SendMessage("OnApplicationFocus",true); _session.StartFreeDrive(); _stage=1; break;
                    case 1:
                        if(_session.Phase!=CarCrashHudInput.RunPhase.Driving)return;
                        _session.Hud.ReleaseControls(); _session.Garage.Select(_index);
                        _drive=new DriveResult { vehicle=_session.Garage.Current.id }; Drives.Add(_drive);
                        _next=Time.fixedTimeAsDouble+1; _stage=2; break;
                    case 2:
                        foreach(var wheel in _session.vehicle.GetComponentsInChildren<WheelCollider>())if(wheel.isGrounded)_drive.grounded++;
                        Check(_drive.grounded==4,"All four wheels support the vehicle on the real road: "+_drive.vehicle+" grounded="+_drive.grounded);
                        _start=_session.vehicle.transform.position; Hold("Accelerator pedal",true,101);
                        _next=Time.fixedTimeAsDouble+1.15; _stage=3; break;
                    case 3:
                        _drive.forwardMetres=_session.vehicle.transform.position.z-_start.z;
                        Check(_drive.forwardMetres>1f && _session.vehicle.ForwardSpeedKmh>5,"The selected vehicle accelerates forward: "+_drive.vehicle+
                            " travel="+_drive.forwardMetres+" speed="+_session.vehicle.ForwardSpeedKmh+" throttle="+_session.vehicle.CurrentThrottle+
                            " brake="+_session.vehicle.CurrentBrake+" phase="+_session.Phase+" start="+_start+" end="+_session.vehicle.transform.position+
                            " rotation="+_session.vehicle.transform.eulerAngles+" rpm="+_session.vehicle.rearLeftCollider.rpm+" steer="+_session.vehicle.frontLeftCollider.steerAngle);
                        _session.Hud.ReleaseControls(); Hold("Reverse pedal",true,102);
                        _next=Time.fixedTimeAsDouble+.12; _stage=4; break;
                    case 4:
                        Check(_session.vehicle.CurrentBrake>0 && _session.vehicle.CurrentThrottle>=0,
                            "REV brakes forward motion before changing direction: "+_drive.vehicle);
                        _reverseDeadline=Time.fixedTimeAsDouble+5; _stage=5; break;
                    case 5:
                        if(_session.vehicle.ForwardSpeedKmh>-3f)
                        {
                            if(Time.fixedTimeAsDouble<_reverseDeadline)return;
                            Check(false,"REV reached backward motion within five seconds: "+_drive.vehicle);
                        }
                        _start=_session.vehicle.transform.position;
                        _next=Time.fixedTimeAsDouble+.75; _stage=6; break;
                    case 6:
                        _drive.reverseMetres=_start.z-_session.vehicle.transform.position.z;
                        Check(_session.vehicle.Reversing && _drive.reverseMetres>.4f,"Holding REV really drives backward: "+_drive.vehicle+" travel="+_drive.reverseMetres);
                        _heading=_session.vehicle.transform.eulerAngles.y; Hold("Steer left",true,103);
                        _next=Time.fixedTimeAsDouble+.75; _stage=7; break;
                    case 7:
                        _drive.reverseHeading=Mathf.DeltaAngle(_heading,_session.vehicle.transform.eulerAngles.y);
                        Check(_drive.reverseHeading>5f,"Reverse steering changes the real heading: "+_drive.vehicle+" heading="+_drive.reverseHeading);
                        _session.Hud.ReleaseControls(); _index++;
                        if(_index<_session.Garage.vehicles.Length){_next=0;_stage=1;break;}
                        _session.Garage.Select(0);
                        Check(_session.vehicle.SpeedKmh == 0 && !_session.vehicle.GetComponent<VehicleImpactEffects>().TireTracksActive,
                            "Replacing a sliding car immediately clears speed and tire marks");
                        _next=Time.fixedTimeAsDouble+.8; _stage=20; break;
                    case 20:
                        Check(!_session.vehicle.GetComponent<VehicleImpactEffects>().TireTracksActive,
                            "A fresh garage selection has no tire trails");
                        _session.vehicle.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * (80f / 3.6f);
                        Hold("Brake pedal", true, 104);
                        _next=Time.fixedTimeAsDouble+.45; _stage=21; break;
                    case 21:
                        var tires = _session.vehicle.GetComponent<VehicleImpactEffects>();
                        var smoke = _session.vehicle.transform.Find("Tyre and engine smoke").GetComponent<ParticleSystem>();
                        Check(tires.TireTracksActive && smoke.particleCount > 0,
                            "Braking from 80 km/h on the real road lays tire tracks and emits smoke");
                        _session.Hud.ReleaseControls();
                        _session.vehicle.ResetForRelaunch(0f);
                        Check(!tires.TireTracksActive && smoke.particleCount == 0,
                            "Vehicle recovery clears tire tracks and smoke before repositioning");
                        _next=Time.fixedTimeAsDouble+.5; _stage=8; break;
                    case 8:
                        var vehicle=_session.vehicle;
                        vehicle.enabled=false;
                        foreach(var wheel in vehicle.GetComponentsInChildren<WheelCollider>())wheel.enabled=false;
                        var body=vehicle.GetComponent<Rigidbody>();
                        body.interpolation=RigidbodyInterpolation.None;
                        body.constraints=RigidbodyConstraints.FreezeRotation|RigidbodyConstraints.FreezePositionY;
                        var wall=GameObject.CreatePrimitive(PrimitiveType.Cube);
                        wall.name="QA collision wall"; wall.transform.position=new Vector3(2.3f,1,-1);
                        wall.transform.localScale=new Vector3(10,2,.5f);
                        vehicle.RecoverAt(new Vector3(2.3f,.16f,-10),Quaternion.identity);
                        body.position=vehicle.transform.position; Physics.SyncTransforms(); body.linearVelocity=Vector3.forward*(80f/3.6f);
                        _next=Time.fixedTimeAsDouble+.42; _stage=9; break;
                    case 9:
                        var effects=_session.vehicle.GetComponent<VehicleImpactEffects>();
                        Check(effects.TotalBursts>0 && effects.LiveParticles>50,"A real 80 km/h scenery crash emits a substantial sparks, dust and glass splash");
                        _session.PauseRun(); _particlesAtPause=effects.LiveParticles;
                        _next=EditorApplication.timeSinceStartup+.8; _stage=10; break;
                    case 10:
                        Check(_session.vehicle.GetComponent<VehicleImpactEffects>().LiveParticles==_particlesAtPause,"Pause freezes the crash particles with the game");
                        _session.ResumeRun(); _next=EditorApplication.timeSinceStartup+3; _stage=11; break;
                    case 11:
                        Check(_session.vehicle.GetComponent<VehicleImpactEffects>().LiveParticles==0,"Crash particles expire without accumulating across a session");
                        StartTrafficImpact("roadbreaker",2350f); _stage=12; break;
                    case 12:
                        if (!TrafficImpactReady()) return;
                        _coupeImpactSpeed=ImpactSpeed();
                        StartTrafficImpact("monster",2350f); _stage=13; break;
                    case 13:
                        if (!TrafficImpactReady()) return;
                        var monsterSpeed=ImpactSpeed();
                        var shove=Mathf.Abs(_trafficTarget.GetComponent<Rigidbody>().linearVelocity.x);
                        Check(monsterSpeed>20f && monsterSpeed>_coupeImpactSpeed+12f && shove>.6f &&
                            _trafficTarget.GetComponent<TrafficCrashVisual>().IsCrushed,
                            $"Monster retains speed, crumples and shoulders a 2,350 kg traffic car aside (coupe {_coupeImpactSpeed:F1}, monster {monsterSpeed:F1} km/h, shove {shove:F1} m/s)");
                        StartTrafficImpact("monster",4100f); _stage=14; break;
                    case 14:
                        if (!TrafficImpactReady()) return;
                        var heavySpeed=ImpactSpeed();
                        Check(heavySpeed<14f && !_trafficTarget.GetComponent<TrafficCrashVisual>().IsCrushed,
                            $"A 4,100 kg truck blocks Monster and keeps its shell shape ({heavySpeed:F1} km/h after impact)");
                        Complete();break;
                }
            }
            catch(Exception error){Failures.Add(error.ToString());Complete();}
        }
        private static void Hold(string name,bool down,int id)
        {
            var pointer=new PointerEventData(EventSystem.current){pointerId=id};
            if(down)ExecuteEvents.Execute(GameObject.Find(name),pointer,ExecuteEvents.pointerDownHandler);
            else ExecuteEvents.Execute(GameObject.Find(name),pointer,ExecuteEvents.pointerUpHandler);
        }

        private static void CheckEditionHardware(string vehicleId, string partName)
        {
            var garage = _session.Garage;
            garage.Select(Array.FindIndex(garage.vehicles, spec => spec.id == vehicleId));
            Check(Array.Exists(garage.visualRoot.GetComponentsInChildren<Transform>(), part => part.name == partName),
                "The selected model has its own exterior hardware: " + vehicleId);
        }

        private static void StartTrafficImpact(string vehicleId, float targetMass)
        {
            if (_trafficTarget != null) _trafficTarget.gameObject.SetActive(false);
            var vehicle = _session.vehicle;
            var garage = _session.Garage;
            garage.Select(Array.FindIndex(garage.vehicles, spec => spec.id == vehicleId));
            var approach = new Vector3(1000f, 15f, -8f);
            vehicle.RecoverAt(approach, Quaternion.identity);
            var car = new GameObject("Fleet QA traffic", typeof(BoxCollider), typeof(Rigidbody));
            car.transform.position = approach + new Vector3(0f, vehicle.GetComponent<BoxCollider>().center.y, 8f);
            var hull = car.GetComponent<BoxCollider>();
            hull.size = new Vector3(1.65f, 1f, 4f);
            var traffic = car.GetComponent<Rigidbody>();
            traffic.mass = targetMass;
            traffic.constraints = RigidbodyConstraints.FreezePositionY | RigidbodyConstraints.FreezeRotation;
            car.AddComponent<MovingTrafficObstacle>();
            var shell = GameObject.CreatePrimitive(PrimitiveType.Cube);
            shell.transform.SetParent(car.transform, false);
            shell.transform.localScale = hull.size;
            shell.GetComponent<Collider>().enabled = false;
            car.AddComponent<TrafficCrashVisual>();
            _trafficTarget = car.AddComponent<TrafficImpactTarget>();
            Physics.SyncTransforms();
            vehicle.GetComponent<Rigidbody>().linearVelocity = Vector3.forward * (60f / 3.6f);
            _trafficDeadline = EditorApplication.timeSinceStartup + 3f;
        }

        private static bool TrafficImpactReady()
        {
            if (_trafficTarget.IsReleased) return true;
            if (EditorApplication.timeSinceStartup < _trafficDeadline) return false;
            throw new TimeoutException("No traffic impact for " + _session.Garage.Current.id);
        }

        private static float ImpactSpeed() => _session.vehicle.GetComponent<Rigidbody>().linearVelocity.z * 3.6f;

        private static void CheckGarageUpgrades()
        {
            var garage = _session.Garage;
            var pickup = Array.FindIndex(garage.vehicles, spec => spec.id == "pickup");
            var monster = Array.FindIndex(garage.vehicles, spec => spec.id == "monster");
            var hauler = Array.FindIndex(garage.vehicles, spec => spec.id == "hauler");
            foreach (var index in new[] { pickup, monster, hauler })
                foreach (GarageUpgrade option in Enum.GetValues(typeof(GarageUpgrade)))
                {
                    var key = GarageCustomization.UpgradeKey(garage.vehicles[index].id, option);
                    TuningPreferences[key] = (PlayerPrefs.HasKey(key), PlayerPrefs.GetInt(key));
                    PlayerPrefs.DeleteKey(key);
                }

            static void Choose(string button) => GameObject.Find(button).GetComponent<Button>().onClick.Invoke();
            var paintKey = GarageCustomization.PaintKey(garage.vehicles[pickup].id);
            var wheelsKey = GarageCustomization.UpgradeKey(garage.vehicles[pickup].id, GarageUpgrade.Wheels);
            TuningPreferences[paintKey] = (PlayerPrefs.HasKey(paintKey), PlayerPrefs.GetInt(paintKey));
            _session.SelectVehicle(pickup);
            var originalPaint = _session.PaintIndex;
            var newPaint = (originalPaint + 1) % 5;
            Choose("Customize ride");
            Choose("Style choice 1.5");
            Check(HasWheelFaces(garage, "Mesh") && !PlayerPrefs.HasKey(wheelsKey),
                "Mesh rims preview on all four wheels without changing stored options");
            Choose("Part detail view");
            Choose("Full car view");
            Choose("Reset style tab");
            Check(garage.GetUpgrade(GarageUpgrade.Wheels) == 0, "Reset restores the factory wheels");
            Choose("Style choice 1.5");
            Choose("Customize Body");
            Choose("Style choice 4." + (newPaint + 1));
            if (!CarCrashHudInput.PaintUnlocked(5)) Choose("Style choice 4.6");
            _session.Hud.SendMessage("RebuildLayout");
            Check(_session.Hud.CustomizationVisible && GameObject.Find("Style choice 4.1") != null &&
                HasWheelFaces(garage, "Mesh"), "Rebuilding the layout preserves the open Body tab and wheel preview");
            Check(_session.PaintIndex == newPaint && garage.GetPaint(originalPaint) == originalPaint,
                "Paint is previewed without changing the stored paint or bypassing the gold unlock");
            Choose("Discard style");
            Check(!_session.Hud.CustomizationVisible && !PlayerPrefs.HasKey(wheelsKey) &&
                garage.GetUpgrade(GarageUpgrade.Wheels) == 0 && _session.PaintIndex == originalPaint,
                "Cancel restores the previous wheels and paint across tabs");

            Choose("Customize ride");
            Check(_session.Hud.CustomizationVisible && GameObject.Find("Customize Wheels") != null,
                "The live garage opens its wheel, light, and body options");
            Choose("Style choice 1.2");
            Check(garage.GetUpgrade(GarageUpgrade.Wheels) == 1 && HasWheelFaces(garage, "Split spoke"),
                "Pickup wheel selection replaces all four visible faces with split spokes");
            GameObject.Find("Customize Lights").GetComponent<Button>().onClick.Invoke();
            Choose("Style choice 1.2");
            Check(garage.GetUpgrade(GarageUpgrade.Headlights) == 1 && garage.HeadlightColor.r > garage.HeadlightColor.b &&
                garage.TryGetHeadlightLenses(out var left, out var right) && left.x < -.1f && right.x > .1f,
                "Warm headlight selection uses the vehicle's separate front lens positions");
            GameObject.Find("Customize Body").GetComponent<Button>().onClick.Invoke();
            Choose("Style choice 4." + (newPaint + 1));
            Choose("Style choice 3.2");
            Check(garage.GetUpgrade(GarageUpgrade.Livery) == 1, "The Body tab applies the first custom racing stripe");
            Choose("Close ride customization");
            Check(!_session.Hud.CustomizationVisible && PlayerPrefs.GetInt(paintKey, -1) == newPaint &&
                PlayerPrefs.GetInt(wheelsKey) == 1, "Saving commits the wheel choice and paint for this pickup");
            GameObject.Find("Compare car").GetComponent<Button>().onClick.Invoke();

            _session.SelectVehicle(monster);
            Check(garage.GetUpgrade(GarageUpgrade.Livery) == 0 &&
                Array.Exists(GameObject.Find("Compare car").GetComponentsInChildren<Text>(),
                    label => label.text == "vs. " + garage.vehicles[pickup].shortName + "   ×"),
                "The monster truck keeps its own livery while comparing with the pickup");
            GameObject.Find("Compare car").GetComponent<Button>().onClick.Invoke();
            Check(garage.GetUpgrade(GarageUpgrade.Wheels) == 0 && garage.GetUpgrade(GarageUpgrade.Headlights) == 0,
                "Switching vehicles keeps the pickup's saved upgrades independent");
            garage.SetUpgrade(GarageUpgrade.Wheels, 3);
            garage.SetUpgrade(GarageUpgrade.Sidewalls, 1);
            garage.SetUpgrade(GarageUpgrade.BodyKit, 2);
            var tires = Array.FindAll(garage.visualRoot.GetComponentsInChildren<MeshFilter>(), filter => filter.name == "Custom tyre sidewall");
            Check(HasWheelFaces(garage, "Beadlock") && tires.Length == 4 && GameObject.Find("Garage body kit") != null &&
                Mathf.Approximately(_session.vehicle.frontLeftCollider.radius, garage.Current.wheelRadius),
                "Monster beadlocks, whitewalls, and recovery fittings preserve the physical wheel radius");

            _session.SelectVehicle(hauler);
            garage.SetUpgrade(GarageUpgrade.AuxiliaryLights, 2);
            garage.SetUpgrade(GarageUpgrade.Headlights, 3);
            var ledBar = GameObject.Find("LED bar housing");
            Check(ledBar != null && garage.HeadlightRange > 55f && garage.HeadlightIntensityScale > 1f,
                "Atlas can fit an LED bar and a distinct rally beam profile");

            _session.SelectVehicle(pickup);
            Check(HasWheelFaces(garage, "Split spoke") && garage.GetUpgrade(GarageUpgrade.Headlights) == 1 &&
                garage.GetUpgrade(GarageUpgrade.Livery) == 1 && _session.PaintIndex == newPaint,
                "Pickup options reload when the model is reinstantiated");
            RestoreTuningPreferences();
        }

        private static bool HasWheelFaces(VehicleGarage garage, string name) =>
            Array.FindAll(garage.visualRoot.GetComponentsInChildren<MeshFilter>(),
                filter => filter.name == "Custom rim face" && filter.sharedMesh != null && filter.sharedMesh.name == name).Length == 4;

        private static void RestoreTuningPreferences()
        {
            foreach (var (key, entry) in TuningPreferences)
            {
                if (entry.had) PlayerPrefs.SetInt(key, entry.value);
                else PlayerPrefs.DeleteKey(key);
            }
            TuningPreferences.Clear();
            PlayerPrefs.Save();
        }
        private static void Check(bool condition,string message)
        { (condition?Checks:Failures).Add(message);Debug.Log("[Fleet QA] "+(condition?"PASS ":"FAIL ")+message); }
        private static void Complete()
        {
            EditorApplication.update-=Tick; Application.logMessageReceived-=OnLog; SessionState.SetBool(ActiveKey,false);
            RestoreTuningPreferences();
            if(_hadVehicle)PlayerPrefs.SetInt("CarCrash.Vehicle",_oldVehicle);else PlayerPrefs.DeleteKey("CarCrash.Vehicle");
            PlayerPrefs.Save(); Directory.CreateDirectory("Builds/Validation");
            var report=new Report{passed=Failures.Count==0,checks=Checks.ToArray(),failures=Failures.ToArray(),drives=Drives.ToArray()};
            File.WriteAllText("Builds/Validation/fleet-qa.json",JsonUtility.ToJson(report,true));
            Debug.Log("FLEET_QA_"+(report.passed?"PASS":"FAIL")+" checks="+Checks.Count+" failures="+Failures.Count);
            if(Application.isBatchMode)EditorApplication.Exit(report.passed?0:1);else EditorApplication.isPlaying=false;
        }
    }
}
