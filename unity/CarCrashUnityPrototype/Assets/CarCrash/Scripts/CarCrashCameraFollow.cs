using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace CarCrash
{
    public sealed class CarCrashCameraFollow : MonoBehaviour
    {
        public enum DrivingView { Chase, Low, Bonnet }

        public Transform target;
        public CrashScoring scoring;
        public Vector3 offset = new(0f, 4.2f, -8.2f);
        public float followSharpness = 7f;
        public float lookAhead = 5f;

        public bool Showcasing { get; private set; }
        public DrivingView View { get; private set; }
        public bool HomeScreen { get; set; }
        public int LastOccludedVehicleCount { get; private set; }

        private Camera _camera;
        private ArcadeVehicleController _vehicle;
        private VehicleGarage _garage;
        private Vector3 VehicleSize => _garage != null && _garage.Current != null ? _garage.Current.size : new Vector3(2.2f,1.3f,4.65f);
        private float _orbit = 38f;
        private Vector3 _pointer;
        private bool _orbitDragging;
        private float _orbitDirection = 1f;
        private bool _autoOrbit = true;
        private bool _garageShowroom;
        private bool _returningFromGarage;
        private bool _snapToDrive;
        private Vector3 _lastDrivePosition;
        private Vector3 _roadForward = Vector3.forward;
        private float _framingSpeed;
        private float _clearanceLimit, _holdClearanceUntil;
        private float _turnLead;
        private StreetCompetition _competition;
        private float _rearView, _holdWideUntil;
        private float _garageDisplayAngle;
        private Rect? _stylePreview;
        private float _zoom, _detailHeading;
        private bool _inspectPart;
        private Vector3 _detailPoint, _detailTarget;
        private float _detailRadius;
        private (float orbit, float direction, bool automatic, float fieldOfView) _roadShowcase;
        private readonly RaycastHit[] _obstructions = new RaycastHit[64];
        private readonly List<Renderer> _showcaseHiddenTraffic = new();

        private readonly List<(Collider collider,Renderer[] renderers)> _trafficBodies=new();
        private readonly List<(Renderer renderer,bool forced)> _nearCameraHidden=new();
        private void Awake() => _camera=GetComponent<Camera>();

        private void Start()
        {
            _competition = GetComponent<CarCrashHudInput>()?.Competition;
            foreach(var traffic in FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None))
                RegisterTraffic(traffic);
        }

        internal void RegisterTraffic(MovingTrafficObstacle traffic) =>
            _trafficBodies.Add((traffic.GetComponent<Collider>(), traffic.GetComponentsInChildren<Renderer>(true)));

        private void OnPreCull()
        {
            RestoreNearCameraTraffic();
            LastOccludedVehicleCount=0;
            if (_garageShowroom) return;
            var preview = Showcasing && target != null;
            var sight = preview ? target.position + Vector3.up * (VehicleSize.y * .5f) - transform.position : Vector3.zero;
            var ray = new Ray(transform.position, sight);
            foreach(var traffic in _trafficBodies)
            {
                if (traffic.collider == null || !traffic.collider.gameObject.activeInHierarchy) continue;
                var bounds = traffic.collider.bounds;
                if (bounds.SqrDistance(transform.position) > 1.2f * 1.2f)
                {
                    if (!preview) continue;
                    // Long trucks and wide orbit angles can place the lens beyond the
                    // static preview clearance. Protect the whole car silhouette.
                    bounds.Expand(VehicleSize.magnitude);
                    if (!bounds.IntersectRay(ray, out var distance) || distance * distance > sight.sqrMagnitude) continue;
                }
                LastOccludedVehicleCount++;
                foreach(var renderer in traffic.renderers)
                {
                    if (renderer == null || !renderer.enabled) continue;
                    _nearCameraHidden.Add((renderer,renderer.forceRenderingOff));renderer.forceRenderingOff=true;
                }
            }
        }
        private void OnPostRender()=>RestoreNearCameraTraffic();
        private void OnDisable()=>RestoreNearCameraTraffic();
        private void RestoreNearCameraTraffic()
        {
            foreach(var hidden in _nearCameraHidden)if(hidden.renderer!=null)hidden.renderer.forceRenderingOff=hidden.forced;
            _nearCameraHidden.Clear();
        }

        private void RefreshShowcaseTraffic()
        {
            foreach (var renderer in _showcaseHiddenTraffic) if (renderer != null) renderer.enabled = true;
            _showcaseHiddenTraffic.Clear();
            if (Showcasing && target != null)
            {
                foreach (var traffic in FindObjectsByType<MovingTrafficObstacle>(FindObjectsSortMode.None))
                {
                    if (Vector3.Distance(traffic.transform.position, target.position) > 12f) continue;
                    foreach (var renderer in traffic.GetComponentsInChildren<Renderer>(true))
                    {
                        if (!renderer.enabled) continue;
                        _showcaseHiddenTraffic.Add(renderer);
                        renderer.enabled = false;
                    }
                }
            }
        }

        public void SetShowcase(bool enabled)
        {
            Showcasing = enabled;
            // Vehicle swaps call this again while the player is on the underground
            // workshop platform. Keep the road preview clear until the car returns.
            if (!_garageShowroom || !enabled) RefreshShowcaseTraffic();
            _snapToDrive = !enabled;
            if (!enabled)
            {
                HomeScreen = false;
                _returningFromGarage = false;
                _camera.ResetProjectionMatrix();
            }
            _orbitDragging = false;
            if (target != null)
            {
                _vehicle = target.GetComponent<ArcadeVehicleController>();
                _garage = target.GetComponent<VehicleGarage>();
            }
        }

        public void RotateShowcase(float degrees)
        {
            _autoOrbit = false;
            _orbit += degrees;
            if (_inspectPart) _orbit = Mathf.Clamp(_orbit, _detailHeading - 38f, _detailHeading + 38f);
        }

        internal void FrameStyle(Rect? preview, GarageUpgrade part = GarageUpgrade.Wheels, bool detail = false)
        {
            _stylePreview = preview;
            _inspectPart = preview.HasValue && detail;
            if (!preview.HasValue)
            {
                _zoom = 0f;
                _orbit = 38f;
                _autoOrbit = true;
                return;
            }
            var ride = _garage.Current;
            var size = ride.size;
            var wheels = part is GarageUpgrade.Wheels or GarageUpgrade.RimFinish or GarageUpgrade.Sidewalls;
            var lights = part is GarageUpgrade.Headlights or GarageUpgrade.AuxiliaryLights;
            var rear = part == GarageUpgrade.BodyKit && !GarageCustomization.IsUtility(ride.id) && _garage.GetUpgrade(part) == 2;
            _autoOrbit = false;
            _detailHeading = wheels ? 80f : lights ? 12f : rear ? 150f : part == GarageUpgrade.WindowTint ? 70f : 32f;
            _orbit = detail ? _detailHeading : wheels ? 59f : lights ? 21f : _detailHeading;
            var center = GarageShowroom.FloorPosition + Vector3.up * (size.y * .5f + .04f);
            _detailTarget = center;
            _detailRadius = size.x * (lights ? .46f : .56f);
            if (wheels)
            {
                // Imported models disagree on left/right. Inspect the face
                // nearest the camera on the positive X side of the stand.
                var hub = ride.wheelCenters[0].x > ride.wheelCenters[1].x ? ride.wheelCenters[0] : ride.wheelCenters[1];
                hub.x = Mathf.Max(hub.x, size.x * .47f);
                _detailTarget = target.TransformPoint(hub);
                _detailRadius = ride.wheelRadius * 1.75f;
            }
            else if (part == GarageUpgrade.WindowTint)
                _detailTarget += new Vector3(size.x * .34f, size.y * .2f, 0);
            else
                _detailTarget += new Vector3(0, rear ? size.y * .2f : part == GarageUpgrade.BodyKit ? -size.y * .18f : 0,
                    size.z * (rear ? -.41f : .41f));
            if (_zoom < .001f) _detailPoint = _detailTarget;
        }

        internal void SetGarageShowroom(bool enabled)
        {
            if (_garageShowroom == enabled) return;
            if (!enabled) FrameStyle(null);
            _garageShowroom = enabled;
            _orbitDragging = false;
            if (enabled)
            {
                _roadShowcase = (_orbit, _orbitDirection, _autoOrbit, _camera.fieldOfView);
                _orbit = _garageDisplayAngle = 38f;
                _orbitDirection = 1f;
                _autoOrbit = true;
                return;
            }
            (_orbit, _orbitDirection, _autoOrbit, _camera.fieldOfView) = _roadShowcase;
            _camera.ResetProjectionMatrix();
            RefreshShowcaseTraffic();
            _returningFromGarage = true;
        }
        public void CycleView()
        {
            View = (DrivingView)(((int)View + 1) % 3);
            _holdClearanceUntil = 0f;
        }

        private void LateUpdate()
        {
            if (target == null || (!Showcasing && !_snapToDrive && Time.timeScale <= 0f)) return;
            var dt = Time.unscaledDeltaTime;
            var blend = 1f - Mathf.Exp(-followSharpness * dt);
            if (Showcasing)
            {
                UpdateShowcase(dt, blend);
                return;
            }

            var localOffset = View == DrivingView.Low ? new Vector3(0f, 1.4f, -5.8f)
                : View == DrivingView.Bonnet ? new Vector3(0f, 1.4f, 1.15f) : offset;
            var size = VehicleSize;
            if (size.y > 1.6f || size.z > 5f)
            {
                var extraHeight = Mathf.Max(0, size.y - 1.3f);
                localOffset.y += extraHeight * (View == DrivingView.Chase ? 1.09f : .65f);
                if (View == DrivingView.Chase) localOffset.z -= extraHeight * .32f;
                if (View != DrivingView.Bonnet) localOffset.z -= Mathf.Max(0,size.z-4.65f)*1.2f;
                else localOffset.z = size.z*.32f;
            }
            var travel = target.position - _lastDrivePosition;
            _lastDrivePosition = target.position;
            // The first countdown frame and recoveries need a fresh pose, even while paused.
            var relocated = _snapToDrive || travel.sqrMagnitude > 12f * 12f;
            _snapToDrive = false;
            if (relocated)
            {
                _turnLead = _rearView = _holdWideUntil = _holdClearanceUntil = 0f;
                blend = 1f;
            }
            // A crash can drop the speed in one physics tick. Ease the framing
            // changes together so the lens doesn't surge forward at contact.
            var roadSpeed = _vehicle != null ? Mathf.Clamp01(_vehicle.SpeedKmh / 200f) : 0f;
            _framingSpeed = relocated ? roadSpeed : Mathf.Lerp(_framingSpeed, roadSpeed, 1f - Mathf.Exp(-6f * dt));
            var speed = _framingSpeed;
            var chase = View == DrivingView.Chase;
            if (chase)
            {
                // Reserve room beneath the rear wheels for touch controls.
                // At cruising speed the wider frame leaves room for the skyline.
                // Pull back on narrow screens, large vehicles and fast approaches.
                float wide = Mathf.InverseLerp(1.28f, 1.68f, _camera.aspect);
                float close = wide * (1f - Mathf.SmoothStep(0f, 1f, speed)) *
                    (1f - Mathf.InverseLerp(1.5f, 2.4f, size.y));
                localOffset.z -= 1.12f - .53f * close;
                localOffset.y += .27f - .32f * close;
                // Let the pursuing car enter the frame before contact without
                // swinging the view away from the road or the driver's exit.
                if (_competition != null && (_competition.RamThreat || _competition.GunThreat))
                    _holdWideUntil = Time.time + .95f;
                _rearView = Mathf.MoveTowards(_rearView, Time.time < _holdWideUntil ? 1f : 0f, dt * 1.65f);
                localOffset += new Vector3(1.25f, 1.9f, -3.65f) * Mathf.SmoothStep(0f, 1f, _rearView);
            }
            if (_camera.aspect < 1.4f && View != DrivingView.Bonnet)
            {
                // Preserve the coupe's screen width when the horizontal FOV narrows.
                var narrow = Mathf.Clamp((chase ? .68f : .8f) / _camera.aspect, 1f, 2f);
                localOffset.z *= narrow;
                localOffset.y *= Mathf.Lerp(1f, 1.28f, Mathf.InverseLerp(1.4f, .5f, _camera.aspect));
            }
            // All views ride with the car horizontally. Follow heading, not the
            // chassis rocking on its suspension. Keep the last valid heading
            // through a rollover instead of suddenly facing world north.
            var planar = Vector3.ProjectOnPlane(target.forward, Vector3.up);
            if (planar.sqrMagnitude > .12f && (relocated || target.up.y > .1f))
                _roadForward = planar.normalized;
            var forward = _roadForward;
            var desired = target.position + Quaternion.LookRotation(forward) * localOffset;
            var previous = transform.position + Vector3.ProjectOnPlane(travel, Vector3.up);
            transform.position = ClearCameraPosition(Vector3.Lerp(previous, desired, blend));
            var aim = target.position + forward * lookAhead + Vector3.up * 1.1f;
            if (chase)
            {
                var steering = _vehicle != null ? _vehicle.CurrentSteer * Mathf.Clamp01(_vehicle.ForwardSpeedKmh / 48f) : 0f;
                _turnLead = Mathf.Lerp(_turnLead, steering, 1f - Mathf.Exp(-5f * dt));
                var road = forward * Mathf.Min(lookAhead, 4.2f + speed * 2.8f)
                    + Vector3.Cross(Vector3.up, forward) * (_turnLead * 1.35f);
                aim = target.position + road + Vector3.up * (.57f + Mathf.Max(0, size.y - 1.4f) * .32f);
                aim -= forward * (_rearView * 3.6f);
            }
            LookAt(aim, blend);
            var boost = _vehicle != null && _vehicle.BoostActive ? 6f : 0f;
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, 54f + speed * (chase ? 9f : 12f) + boost,
                relocated ? 1f : 1f - Mathf.Exp(-4.2f * dt));
        }

        private void UpdateShowcase(float dt, float blend)
        {
            var portrait = _camera.aspect < 1.4f;
            var garagePreview = _garageShowroom ? _stylePreview ?? GaragePreview(portrait) : default;
            if (Input.GetMouseButtonDown(0))
            {
                var overUi = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
                if (Input.touchCount > 0 && EventSystem.current != null)
                    overUi |= EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId);
                _pointer = Input.mousePosition;
                var withinPreview = !_garageShowroom || garagePreview.Contains(new Vector2(_pointer.x / Screen.width, _pointer.y / Screen.height));
                _orbitDragging = !overUi && withinPreview;
            }
            if (!Input.GetMouseButton(0)) _orbitDragging = false;
            if (_orbitDragging)
            {
                RotateShowcase((Input.mousePosition.x - _pointer.x) * 0.22f);
                _pointer = Input.mousePosition;
            }
            else if (_autoOrbit)
            {
                if (_orbit > 68f) _orbitDirection = -1f;
                if (_orbit < 24f) _orbitDirection = 1f;
                _orbit += dt * 1.5f * _orbitDirection;
            }

            if (_garageShowroom)
            {
                FrameGarageVehicle(garagePreview, portrait, blend);
                return;
            }
            var angle = _orbit * Mathf.Deg2Rad;
            // Keep the whole body in the much narrower horizontal field of view on phones.
            var radius = portrait ? Mathf.Clamp((HomeScreen ? 5.75f : 6.6f) / _camera.aspect, 8.5f, 20f) : HomeScreen ? 7.35f : 7.4f;
            var size = VehicleSize;
            radius *= Mathf.Max(1f,size.z/4.65f,size.y/2.1f);
            // Large trucks still need a street-sized orbit. Pulling far outside the
            // road can put a building between the lens and the vehicle on phones.
            if (portrait) radius = Mathf.Min(radius,12f);
            var radial = new Vector3(Mathf.Sin(angle) * radius, (HomeScreen ? 1.48f : portrait ? 2.5f : 1.95f)+Mathf.Max(0,size.y-1.3f)*.6f, Mathf.Cos(angle) * radius);
            var desired = ClearCameraPosition(target.position + radial);
            transform.position = _returningFromGarage ? desired : ClearCameraPosition(Vector3.Lerp(transform.position, desired, blend * 0.45f));
            _returningFromGarage = false;
            var focusHeight = portrait ? HomeScreen ? .43f : -1.45f : HomeScreen ? .35f : .1f;
            focusHeight += Mathf.Max(0,size.y-1.3f)*(!HomeScreen ? .1f : .45f);
            var focus = target.position + Vector3.up * focusHeight;
            // Place the live car beside the menu on wide screens.
            var framingRight = Vector3.Cross(Vector3.up, (focus - transform.position).normalized).normalized;
            focus -= framingRight * (portrait ? 0f : HomeScreen ? 1.87f : 1.65f);
            // Position already eases around the orbit; aim at the car throughout
            // fast drags so it cannot leave the frame while rotation catches up.
            LookAt(focus, 1f);
            var clearDistance = Vector3.Distance(transform.position, target.position);
            var baseFov = portrait ? 46f : 43f;
            var framingFov = 2f * Mathf.Atan(Mathf.Tan(baseFov * Mathf.Deg2Rad * 0.5f) * radius / Mathf.Max(3f, clearDistance)) * Mathf.Rad2Deg;
            if (portrait)
            {
                var bodyWidth = Mathf.Abs(Mathf.Sin(angle))*size.z+Mathf.Abs(Mathf.Cos(angle))*size.x;
                framingFov = Mathf.Max(framingFov,2f*Mathf.Atan(bodyWidth/(2f*Mathf.Max(3f,clearDistance)*_camera.aspect*(HomeScreen ? .9f : .85f)))*Mathf.Rad2Deg);
            }
            if (portrait && !HomeScreen)
                framingFov = Mathf.Max(framingFov,2f*Mathf.Atan((size.y+size.z*.25f)/(2f*Mathf.Max(3f,clearDistance)*.23f))*Mathf.Rad2Deg);
            _camera.fieldOfView = Mathf.Lerp(_camera.fieldOfView, Mathf.Clamp(framingFov, baseFov, portrait ? 95f : 75f), blend);
        }

        private static Rect GaragePreview(bool portrait)
        {
            var safe = Screen.safeArea;
            var width = Mathf.Max(1f, Screen.width);
            var height = Mathf.Max(1f, Screen.height);
            // The garage sheet is sized in canvas units and anchored inside the safe area.
            if (portrait)
            {
                var sheet = Mathf.Min(408f * height / 900f, safe.height * .59f);
                return Rect.MinMaxRect(safe.xMin / width, (safe.yMin + sheet) / height,
                    safe.xMax / width, safe.yMax / height);
            }

            var scale = height / (height < 540f ? 480f : 720f);
            var panel = Mathf.Min(392f * scale, .49f * safe.width - 12f * scale);
            return Rect.MinMaxRect((safe.xMin + panel + 22f * scale) / width, safe.yMin / height,
                safe.xMax / width, safe.yMax / height);
        }

        private void FrameGarageVehicle(Rect preview, bool portrait, float blend)
        {
            _garageDisplayAngle = Mathf.LerpAngle(_garageDisplayAngle, _orbit, blend);
            var angle = _garageDisplayAngle * Mathf.Deg2Rad;
            var pitch = (portrait ? 10f : 13f) * Mathf.Deg2Rad;
            var radial = new Vector3(Mathf.Sin(angle) * Mathf.Cos(pitch), Mathf.Sin(pitch), Mathf.Cos(angle) * Mathf.Cos(pitch));
            var right = Vector3.Cross(Vector3.up, -radial).normalized;
            var up = Vector3.Cross(-radial, right);
            var size = VehicleSize;
            // Preserve a usable horizontal angle on tall phones so the Atlas can
            // orbit inside the workshop without moving the camera through its walls.
            var previewAspect = Mathf.Max(.26f, _camera.aspect * preview.width);
            var fov = portrait ? Mathf.Max(45f, 2f * Mathf.Atan(.226f / previewAspect) * Mathf.Rad2Deg) : 40f;
            var slope = Mathf.Tan(fov * Mathf.Deg2Rad * .5f);
            var horizontal = slope * _camera.aspect * Mathf.Max(.12f, preview.width * .88f);
            var vertical = slope * Mathf.Max(.12f, preview.height * (portrait ? .68f : .64f));
            var extents = size * .5f + new Vector3(.16f, .16f, .22f);

            // Fit all eight corners, including the near bumper, across a complete orbit.
            var distance = 4.8f;
            for (var corner = 0; corner < 8; corner++)
            {
                var point = new Vector3((corner & 1) == 0 ? -extents.x : extents.x,
                    (corner & 2) == 0 ? -extents.y : extents.y, (corner & 4) == 0 ? -extents.z : extents.z);
                var fit = Mathf.Max(Mathf.Abs(Vector3.Dot(right, point)) / horizontal, Mathf.Abs(Vector3.Dot(up, point)) / vertical);
                distance = Mathf.Max(distance, Vector3.Dot(radial, point) + fit);
            }
            var focus = GarageShowroom.FloorPosition + Vector3.up * (size.y * .5f + .04f);
            if (_stylePreview.HasValue)
            {
                // Approach the part only once the camera faces its side of the car.
                var facing = 1f - Mathf.InverseLerp(38f, 80f, Mathf.Abs(Mathf.DeltaAngle(_garageDisplayAngle, _detailHeading)));
                _zoom = Mathf.Lerp(_zoom, _inspectPart ? facing : 0f, blend);
                _detailPoint = Vector3.Lerp(_detailPoint, _detailTarget, blend);
                focus = Vector3.Lerp(focus, _detailPoint, _zoom);
                distance = Mathf.Lerp(distance, _detailRadius / Mathf.Min(horizontal, vertical), _zoom);
            }
            transform.SetPositionAndRotation(focus + radial * distance, Quaternion.LookRotation(-radial, Vector3.up));
            _camera.fieldOfView = fov;
            _camera.ResetProjectionMatrix();
            var lens = _camera.projectionMatrix;
            lens[0, 2] = 1f - preview.center.x * 2f;
            lens[1, 2] = 1f - preview.center.y * 2f;
            _camera.projectionMatrix = lens;
        }

        private Vector3 ClearCameraPosition(Vector3 desired)
        {
            var origin = target.position + Vector3.up * Mathf.Max(1.05f,VehicleSize.y*.6f);
            var delta = desired - origin;
            var distance = delta.magnitude;
            if (distance < 0.05f) return desired;
            var count = Physics.SphereCastNonAlloc(origin, 0.28f, delta / distance, _obstructions,
                distance, ~0, QueryTriggerInteraction.Ignore);
            var clearance = distance;
            for (var i = 0; i < count; i++)
            {
                var hit = _obstructions[i];
                // Player, traffic and detached bodywork should not pull the camera in.
                if (hit.collider.attachedRigidbody != null || hit.collider.transform.IsChildOf(target)) continue;
                clearance = Mathf.Min(clearance, Mathf.Max(0.55f, hit.distance - 0.1f));
            }
            if (!Showcasing && View != DrivingView.Bonnet)
            {
                // At a wall edge the cast can alternate between blocked and open.
                // Shorten the boom immediately, then require a clear interval
                // before easing back out. Never delay an inward correction.
                if (clearance < distance)
                {
                    _clearanceLimit = Time.unscaledTime < _holdClearanceUntil
                        ? Mathf.Min(_clearanceLimit, clearance) : clearance;
                    _holdClearanceUntil = Time.unscaledTime + .12f;
                }
                if (Time.unscaledTime < _holdClearanceUntil) clearance = Mathf.Min(clearance, _clearanceLimit);
            }
            return origin + delta / distance * clearance;
        }

        private void LookAt(Vector3 point, float blend)
        {
            transform.rotation = Quaternion.Slerp(transform.rotation,
                Quaternion.LookRotation(point - transform.position, Vector3.up), blend);
        }
    }
}
