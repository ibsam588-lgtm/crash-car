using UnityEngine;

namespace CarCrash
{
    // Set the flight pose before the ordinary driving assists and camera sample it.
    [DefaultExecutionOrder(-50)]
    public sealed class CoastalDrive : MonoBehaviour
    {
        private const string RainKey = "CarCrash.CoastalRain";
        private const float MinimumSpeed = 35f;
        private const float TrickWindow = .59f;
        public float TrickRemaining => Airborne && _axis == Vector3.zero
            ? Mathf.Clamp01(1f - _airTime / TrickWindow) : 0f;
        private const float TrickDuration = .77f;
        private static bool? _rainEnabled;
        public static bool RainEnabled => _rainEnabled ??= CoastWallet.GetInt(RainKey) == 1;

        public static void SetRainEnabled(bool enabled)
        {
            _rainEnabled = enabled;
            CoastWallet.SetInt(RainKey, enabled ? 1 : 0);
            if (!Application.isBatchMode) PlayerPrefs.Save();
        }

        public int Landings { get; private set; }
        public int Tricks { get; private set; }
        public int StuntPoints { get; private set; }
        public float LongestJump { get; private set; }
        public bool Airborne { get; private set; }
        public string Hint { get; private set; } = string.Empty;
        private CarCrashHudInput _game;
        private ArcadeVehicleController _car;
        private Rigidbody _body;
        private CoastalRain _rain;
        private StuntRamps _ramps;
        private Transform _flightTarget, _originalTarget;
        private Vector3 _origin, _axis;
        private Quaternion _heading;
        private float _airTime, _trickStart, _hintUntil;
        private int _damageAtLaunch;
        private bool _clearedDeck, _completed;
        private bool FreeDrive => _game != null && _game.Mode == CarCrashHudInput.DriveMode.FreeDrive;
        private bool Driving => _game.Phase == CarCrashHudInput.RunPhase.Driving;
        private bool InGarage => _game.Phase == CarCrashHudInput.RunPhase.Showroom;

        public void Initialize(CarCrashHudInput game)
        {
            _game = game;
            _car = game.vehicle;
            _body = _car.GetComponent<Rigidbody>();
            _rain = new CoastalRain(_car);
            _ramps = new StuntRamps();
            _flightTarget = new GameObject("Jump camera horizon").transform;
        }

        private void Update()
        {
            if (_game == null) return;
            var active = FreeDrive && (Driving || _game.Phase is CarCrashHudInput.RunPhase.Paused or CarCrashHudInput.RunPhase.Countdown);
            _ramps.SetActive(active);
            if (!active && Airborne) ResetJump();
            if (Airborne && Input.GetKeyDown(KeyCode.T)) Trick();
        }

        private void LateUpdate()
        {
            if (_game == null) return;
            if (Airborne) _flightTarget.SetPositionAndRotation(_car.transform.position, _heading);
            _rain.Tick(transform, _body, _game.Garage?.Current, RainEnabled, _game.Phase);
        }

        private void OnPreCull()
        {
            if (_game != null && !InGarage) _rain.BeforeRender();
        }

        private void OnPostRender() => _rain?.AfterRender();

        private void FixedUpdate()
        {
            if (!FreeDrive || !Driving || !_car.LaunchReady || _game.scoring.WaitingForDriver) return;
            if (Airborne)
            {
                Fly();
                return;
            }
            if (Time.time < _hintUntil) return;
            Hint = string.Empty;
            foreach (var deck in _ramps.Decks)
            {
                var p = deck.InverseTransformPoint(_body.position);
                if (p.z < -33 || p.z > StuntRamps.Length + .8f || Mathf.Abs(p.x) > .48f ||
                    Vector3.Dot(deck.forward, _car.transform.forward) < .82f) continue;
                var ready = Vector3.Dot(_body.linearVelocity, deck.forward) * 3.6f >= MinimumSpeed;
                Hint = !ready ? "Reach 35 km/h to jump" : "Ramp ahead   •   Hit Trick after takeoff";
                if (p.z >= StuntRamps.Length - 1.4f && p.y > .6f && p.y < 2.15f && ready)
                {
                    Launch();
                }
                break;
            }
        }

        private void Launch()
        {
            Airborne = _car.StuntFlight = true;
            _origin = _body.position;
            _heading = Quaternion.LookRotation(Vector3.ProjectOnPlane(_car.transform.forward, Vector3.up));
            _damageAtLaunch = _game.scoring.DamageRevision;
            _airTime = 0;
            _clearedDeck = _completed = false;
            _axis = Vector3.zero;
            _originalTarget = _game.CameraRig.target;
            _flightTarget.SetPositionAndRotation(_origin, _heading);
            _game.CameraRig.target = _flightTarget;

            // Preserve approach speed. The spring-assisted lip gives a low-speed
            // jump enough airtime to complete one trick without infinite flight.
            var velocity = _body.linearVelocity;
            velocity.y = Mathf.Lerp(7.1f, 8.4f, Mathf.InverseLerp(35, 125, _car.SpeedKmh));
            _body.linearVelocity = velocity;
            _body.angularVelocity = Vector3.zero;
            Hint = "Trick to spin   •   Steer + Trick to roll";
            if (_car.BoostActive) Trick();
        }

        // Nitro selects a flat spin. Steering at the same time selects a left/right roll.
        public void Trick()
        {
            if (!Driving || TrickRemaining <= 0f) return;
            var steer = _car.CurrentSteer;
            _axis = Mathf.Abs(steer) > .2f ? -Mathf.Sign(steer) * Vector3.forward : Vector3.up;
            _trickStart = Mathf.Max(.12f, _airTime);
            Hint = _axis == Vector3.up ? "360 spin" : "Barrel roll";
        }

        private void Fly()
        {
            _airTime += Time.fixedDeltaTime;
            int wheels = (_car.frontLeftCollider.isGrounded ? 1 : 0) + (_car.frontRightCollider.isGrounded ? 1 : 0) +
                (_car.rearLeftCollider.isGrounded ? 1 : 0) + (_car.rearRightCollider.isGrounded ? 1 : 0);
            if (wheels == 0 && _body.position.y > 1.8f) _clearedDeck = true;
            if (_airTime > 3f || _game.scoring.DamageRevision != _damageAtLaunch ||
                (!_clearedDeck && _airTime > .4f) || _body.position.y < -.5f)
            {
                ResetJump();
                return;
            }

            if (_clearedDeck && _airTime > .45f && wheels >= 2 && _body.linearVelocity.y < 1.5f)
            {
                var distance = Vector3.ProjectOnPlane(_body.position - _origin, Vector3.up).magnitude;
                if (distance >= 6 && _car.transform.up.y > .84f) Land(distance);
                else ResetJump();
                return;
            }

            var rotation = _heading;
            if (_axis != Vector3.zero)
            {
                var phase = Mathf.Clamp01((_airTime - _trickStart) / TrickDuration);
                rotation *= Quaternion.AngleAxis(Mathf.SmoothStep(0, 360, phase), _axis);
                _completed = phase >= 1;
            }
            if (_completed || (_axis == Vector3.zero && _airTime >= TrickWindow)) Hint = "Stick the landing";
            _body.angularVelocity = Vector3.zero;
            _body.MoveRotation(rotation);
            if (_body.position.y < .85f && _body.linearVelocity.y < -5)
            {
                var velocity = _body.linearVelocity;
                velocity.y = -5;
                _body.linearVelocity = velocity;
            }
        }

        private void Land(float metres)
        {
            Landings++;
            LongestJump = Mathf.Max(LongestJump, metres);
            if (_completed) Tricks++;
            var label = !_completed ? "Clean jump" : _axis == Vector3.up ? "360 spin" : "Barrel roll";
            var points = 100 + Mathf.RoundToInt(metres) * 12 + (_completed ? 450 : 0);
            StuntPoints += points;
            // The score receipt already shows the points. Include distance there
            // and release the centre banner for the next navigation instruction.
            _game.scoring.RegisterStunt(points, $"{label}  {Mathf.FloorToInt(metres)} m");
            ResetJump();
            _hintUntil = Time.time + 2;
        }

        public void ResetJump()
        {
            if (_car != null) _car.StuntFlight = false;
            if (_game != null && _game.CameraRig != null && _game.CameraRig.target == _flightTarget)
                _game.CameraRig.target = _originalTarget;
            Airborne = false;
            Hint = string.Empty;
            _hintUntil = 0;
        }

        private void OnDisable()
        {
            ResetJump();
            _rain?.AfterRender();
        }

        private void OnDestroy()
        {
            _rain?.Dispose();
            _ramps?.Dispose();
            if (_flightTarget != null) Destroy(_flightTarget.gameObject);
        }
    }
}
