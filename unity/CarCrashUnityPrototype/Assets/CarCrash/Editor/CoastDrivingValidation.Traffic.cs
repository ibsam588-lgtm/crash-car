using CarCrash;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace CarCrashEditor
{
    public static partial class CoastDrivingValidation
    {
        private static MovingTrafficObstacle _prototype, _traffic;
        private static GameObject _wall;
        private static readonly Vector3 Lane = new(2.3f, .14f, -190f);
        private static bool _capturedHit;

        private static void PlaceCar(float forward, float right = 0f)
        {
            if (_traffic != null) _traffic.gameObject.SetActive(false);
            _traffic = Object.Instantiate(_prototype,
                new Vector3(Lane.x + right, .05f, Lane.z + forward), Quaternion.identity);
            _traffic.velocity = Vector3.zero;
            _traffic.laneJitter = 0;
            _traffic.observer = _game.vehicle.transform;
            _traffic.gameObject.SetActive(true);
            Physics.SyncTransforms();
            _startHits = _game.scoring.Hits;
            _startDamage = _game.scoring.DamageRevision;
            _since = Time.time;
        }

        private static void ResetProbe()
        {
            _game.Hud.ReleaseControls();
            _game.vehicle.RecoverAt(Lane, Quaternion.identity);
            _since = Time.time;
            _step++;
        }

        private static void TickTraffic()
        {
            if (_step == 16)
            {
                if (!FindSession()) return;
                _game.StartFreeDrive();
                _step++;
                return;
            }
            if (_game.Phase != CarCrashHudInput.RunPhase.Driving) return;
            float age = Time.time - _since;
            var body = _game.vehicle.GetComponent<Rigidbody>();
            var hull = _game.vehicle.GetComponent<BoxCollider>();
            switch (_step)
            {
                case 17:
                    ResetProbe();
                    break;
                case 18:
                    if (age < .6f) return;
                    // Travel rapidly along the other car's side, but close the lateral gap slowly.
                    float edge = hull.bounds.extents.x + _prototype.GetComponent<BoxCollider>().size.x * .5f;
                    PlaceCar(.8f, edge + .04f);
                    body.linearVelocity = new Vector3(2.1f, 0, 19);
                    _step++;
                    break;
                case 19:
                    if (age < .7f) return;
                    Check(_traffic.Nudged && _game.scoring.Hits == _startHits && _game.scoring.DamageRevision == _startDamage,
                        "A shallow 68 km/h sideswipe rolls traffic without false crash points or body damage");
                    Check(body.position.z > Lane.z + 7f, "A sideswipe retains forward motion");
                    _traffic.gameObject.SetActive(false);
                    ResetProbe();
                    break;
                case 20:
                    if (age < .6f) return;
                    PlaceCar(-5.6f);
                    ExecuteEvents.Execute(GameObject.Find("Reverse pedal"),
                        new PointerEventData(EventSystem.current) {pointerId=146}, ExecuteEvents.pointerDownHandler);
                    _step++;
                    break;
                case 21:
                    if (age < 2.6f) return;
                    Check(_traffic.IsReleased && body.position.z < Lane.z - 2.5f && _game.scoring.Hits == _startHits,
                        $"Reversing nudges a real SUV without ghosting or free points ({Lane.z - body.position.z:F1} m)");
                    _traffic.gameObject.SetActive(false);
                    ResetProbe();
                    break;
                case 22:
                    if (age < .6f) return;
                    PlaceCar(11f);
                    _wall = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    _wall.transform.localScale = new Vector3(.5f, 1.1f, 29f);
                    _wall.transform.position = new Vector3(Lane.x + 1.85f, .55f, Lane.z + 16f);
                    Physics.SyncTransforms();
                    body.linearVelocity = Vector3.forward * 23;
                    _capturedHit = false;
                    _step++;
                    break;
                case 23:
                    if (_traffic.IsReleased && !_capturedHit && age > .4f)
                    {
                        Capture("contact");
                        _capturedHit = true;
                    }
                    if (age < 1.8f) return;
                    Check(_traffic.IsReleased && _traffic.transform.position.x < Lane.x - 2f,
                        $"Blocked shoulder sends traffic into the open lane ({Lane.x - _traffic.transform.position.x:F1} m)");
                    Check(_game.scoring.Hits == _startHits + 1, "The hard hit on the real SUV scores once");
                    _wall.SetActive(false);
                    var wreck = _traffic.transform.position;
                    _game.vehicle.RecoverAt(new Vector3(wreck.x, Lane.y, wreck.z - 10f), Quaternion.identity);
                    _step++;
                    break;
                case 24:
                    if (age < 6f) return;
                    Check(_traffic.transform.position.y >= -.04f, "Wreck settles with tyres above the road surface");
                    Check(_traffic.gameObject.activeSelf && _traffic.IsReleased &&
                        !Physics.GetIgnoreCollision(hull, _traffic.GetComponent<BoxCollider>()),
                        "Visible wreck remains present and solid after six seconds");
                    Capture("wreck");
                    _game.vehicle.RecoverAt(Lane + Vector3.forward * 90, Quaternion.identity);
                    _since = Time.time;
                    _step++;
                    break;
                case 25:
                    if (age < 2.5f) return;
                    Check(_traffic.gameObject.activeSelf && !_traffic.IsReleased &&
                        _traffic.Body.isKinematic && !_traffic.GetComponent<TrafficCrashVisual>().IsCrushed,
                        "Out-of-view wreck returns to service in an empty lane");
                    _game.ReturnHome();
                    _step = 13;
                    break;
            }
        }
    }
}
