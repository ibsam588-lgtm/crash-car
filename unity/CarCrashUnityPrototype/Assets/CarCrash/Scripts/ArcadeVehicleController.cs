using UnityEngine;

namespace CarCrash
{
    [RequireComponent(typeof(Rigidbody))]
    public sealed class ArcadeVehicleController : MonoBehaviour
    {
        [Header("Wheel Colliders")]
        public WheelCollider frontLeftCollider;
        public WheelCollider frontRightCollider;
        public WheelCollider rearLeftCollider;
        public WheelCollider rearRightCollider;

        [Header("Wheel Visuals")]
        public Transform frontLeftVisual;
        public Transform frontRightVisual;
        public Transform rearLeftVisual;
        public Transform rearRightVisual;

        [Header("Handling")]
        public float maxMotorTorque = 1650f;
        public float maxSteerAngle = 29f;
        public float brakeTorque = 3200f;
        public float handbrakeTorque = 5200f;
        public float downforce = 85f;
        public float boostMultiplier = 1.45f;
        public float arcadeDriveAcceleration = 0f;
        public bool autoAccelerate = true;
        public float launchDelaySeconds = 5.6f;
        public float maxSpeedKmh = 188f;
        public float collisionVelocityCapKmh = 235f;
        public float lateralDamping = 3.6f;
        public float uprightAssist = 4.2f;
        public float reverseSpeedKmh = 32f;
        public bool allWheelDrive;

        public float SpeedKmh { get; private set; }
        public float ForwardSpeedKmh => _body != null ? Vector3.Dot(_body.linearVelocity, transform.forward) * 3.6f : 0f;
        public bool Reversing => CurrentThrottle < -0.01f || ForwardSpeedKmh < -1f;
        public float CurrentSteer { get; private set; }
        public float CurrentThrottle { get; private set; }
        internal float RequestedThrottle => _useMobileInput ? _mobileThrottle : CurrentThrottle;
        public float CurrentBrake { get; private set; }
        public bool BoostActive => _boostTimer > 0f;
        public float BoostCharge { get; private set; } = 1f;
        public bool LaunchReady => Time.time >= _launchAt;

        private Rigidbody _body;
        private float _mobileSteer;
        private float _mobileThrottle;
        private float _mobileBrake;
        private bool _useMobileInput;
        private float _boostTimer;
        private float _launchAt;
        private float _wheelResetUntil;
        private Vector3 _spawnPosition;
        private Quaternion _spawnRotation;
        private Quaternion _frontLeftRotationOffset = Quaternion.identity;
        private Quaternion _frontRightRotationOffset = Quaternion.identity;
        private Quaternion _rearLeftRotationOffset = Quaternion.identity;
        private Quaternion _rearRightRotationOffset = Quaternion.identity;

        public void ConfigureVehicle(GarageVehicle spec)
        {
            if (_body == null) _body = GetComponent<Rigidbody>();
            _body.mass = spec.mass;
            _body.centerOfMass = new Vector3(0f, spec.size.y > 2f ? 0.35f : -0.22f, 0.10f);
            maxSpeedKmh = spec.topSpeed;
            reverseSpeedKmh = spec.reverseSpeed;
            // Torque follows wheel radius and supported weight instead of spinning
            // a large tire thousands of RPM while the chassis barely moves.
            maxMotorTorque = spec.mass * spec.wheelRadius * 1.8f;
            allWheelDrive = spec.allWheelDrive;
            arcadeDriveAcceleration = spec.acceleration;
            maxSteerAngle = spec.steering;
            brakeTorque = spec.mass * 4.8f;
            handbrakeTorque = spec.mass * 7f;
            _frontLeftRotationOffset = WheelRotationOffset(frontLeftCollider, frontLeftVisual);
            _frontRightRotationOffset = WheelRotationOffset(frontRightCollider, frontRightVisual);
            _rearLeftRotationOffset = WheelRotationOffset(rearLeftCollider, rearLeftVisual);
            _rearRightRotationOffset = WheelRotationOffset(rearRightCollider, rearRightVisual);
        }

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _body.mass = 1350f;
            _body.centerOfMass = new Vector3(0f, -0.28f, 0.12f);
            _body.interpolation = RigidbodyInterpolation.Interpolate;
            _body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            _body.linearDamping = 0.025f;
            _body.angularDamping = 0.55f;
            _spawnPosition = transform.position;
            _spawnRotation = transform.rotation;
            _launchAt = Time.time + launchDelaySeconds;
            _frontLeftRotationOffset = WheelRotationOffset(frontLeftCollider, frontLeftVisual);
            _frontRightRotationOffset = WheelRotationOffset(frontRightCollider, frontRightVisual);
            _rearLeftRotationOffset = WheelRotationOffset(rearLeftCollider, rearLeftVisual);
            _rearRightRotationOffset = WheelRotationOffset(rearRightCollider, rearRightVisual);
        }

        public void SetMobileInput(float steer, float throttle, float brake)
        {
            _useMobileInput = true;
            _mobileSteer = Mathf.Clamp(steer, -1f, 1f);
            _mobileThrottle = Mathf.Clamp(throttle, -1f, 1f);
            _mobileBrake = Mathf.Clamp01(brake);
        }

        public void ClearMobileInput()
        {
            _useMobileInput = false;
            _mobileSteer = 0f;
            _mobileThrottle = 0f;
            _mobileBrake = 0f;
        }

        public void Boost(float seconds = 1.4f)
        {
            TryBoost(seconds);
        }

        public bool TryBoost(float seconds = 1.4f)
        {
            if (!LaunchReady || BoostActive || BoostCharge < 0.35f || Time.timeScale <= 0f)
            {
                return false;
            }
            BoostCharge -= 0.35f;
            _boostTimer = Mathf.Clamp(seconds, 0.1f, 2f);
            return true;
        }

        public void ResetForRelaunch(float delaySeconds = 1.15f)
        {
            _steadyUntil = 0f;
            // The wheel reset suspends telemetry for a quarter second. Publish
            // zero speed immediately so the last slide cannot seed a fresh trail.
            SpeedKmh = CurrentSteer = CurrentThrottle = CurrentBrake = 0f;
            GetComponent<VehicleImpactEffects>()?.ResetTireTrails();
            transform.SetPositionAndRotation(_spawnPosition, _spawnRotation);
            _body.position = _spawnPosition;
            _body.rotation = _spawnRotation;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _boostTimer = 0f;
            _mobileSteer = 0f;
            _mobileThrottle = 0f;
            _mobileBrake = 0f;
            _launchAt = Time.time + delaySeconds;
            _wheelResetUntil = Time.time + 0.25f;
            ResetWheelSpin();
            Physics.SyncTransforms();
        }

        public void RecoverAt(Vector3 position, Quaternion rotation)
        {
            _spawnPosition = position;
            _spawnRotation = rotation;
            ResetForRelaunch(0f);
        }

        private void FixedUpdate()
        {
            if (!LaunchReady)
            {
                HoldAtLaunch();
                return;
            }
            if (Time.time < _wheelResetUntil)
            {
                ResetWheelSpin();
                _body.linearVelocity = Vector3.zero;
                _body.angularVelocity = Vector3.zero;
                return;
            }

            var steer = _useMobileInput ? _mobileSteer : Input.GetAxisRaw("Horizontal");
            var throttle = _useMobileInput ? _mobileThrottle : Input.GetAxis("Vertical");
            var brake = _useMobileInput ? _mobileBrake : (Input.GetKey(KeyCode.Space) ? 1f : 0f);
            var handbrake = Input.GetKey(KeyCode.LeftShift) ? 1f : 0f;

            SpeedKmh = _body.linearVelocity.magnitude * 3.6f;
            _boostTimer = Mathf.Max(0f, _boostTimer - Time.fixedDeltaTime);
            if (!BoostActive)
            {
                BoostCharge = Mathf.Min(1f, BoostCharge + Time.fixedDeltaTime * 0.10f);
            }
            if (autoAccelerate && !_useMobileInput && Mathf.Abs(throttle) < 0.05f && brake < 0.05f)
            {
                throttle = 1f;
            }

            if (Mathf.Abs(steer) > .05f) _steadyUntil = 0f;
            CurrentSteer = SteeringResponse.Step(CurrentSteer, steer, SpeedKmh, Time.fixedUnscaledDeltaTime, Steering);
            CurrentThrottle = throttle;
            CurrentBrake = brake;

            var speedLimit = throttle < 0f ? reverseSpeedKmh : _boostTimer > 0f ? maxSpeedKmh * 1.10f : maxSpeedKmh;
            var torqueFalloff = Mathf.Clamp01(1f - Mathf.InverseLerp(speedLimit * 0.82f, speedLimit, SpeedKmh));
            var torque = throttle * maxMotorTorque * torqueFalloff;
            if (_boostTimer > 0f && throttle > 0.1f)
            {
                torque *= boostMultiplier;
            }

            if (!StuntFlight && arcadeDriveAcceleration > 0f && Mathf.Abs(throttle) > 0.01f)
            {
                var boostForce = _boostTimer > 0f && throttle > 0f ? 1.18f : throttle < 0f ? 0.65f : 1f;
                _body.AddForce(transform.forward * (throttle * arcadeDriveAcceleration * torqueFalloff * boostForce), ForceMode.Acceleration);
            }

            var steerAngle = SteeringResponse.WheelFraction(CurrentSteer, SpeedKmh) * maxSteerAngle;
            frontLeftCollider.steerAngle = frontRightCollider.steerAngle = steerAngle;
            if (!StuntFlight && brake < 0.05f && handbrake < 0.05f)
                AssistLowSpeedTurn(steerAngle);

            frontLeftCollider.motorTorque = frontRightCollider.motorTorque = allWheelDrive ? torque*.5f : 0f;
            rearLeftCollider.motorTorque = rearRightCollider.motorTorque = allWheelDrive ? torque*.5f : torque;

            var wheelBrake = brake * brakeTorque + handbrake * handbrakeTorque;
            frontLeftCollider.brakeTorque = brake * brakeTorque;
            frontRightCollider.brakeTorque = brake * brakeTorque;
            rearLeftCollider.brakeTorque = wheelBrake;
            rearRightCollider.brakeTorque = wheelBrake;

            if (!StuntFlight) _body.AddForce(-transform.up * downforce * _body.linearVelocity.magnitude, ForceMode.Force);
            ApplyStability(speedLimit);
            if (Time.fixedTime < _steadyUntil) SteadyAfterImpact(handbrake);
            ClampVelocity(collisionVelocityCapKmh);
        }

        private void LateUpdate()
        {
            SyncWheel(frontLeftCollider, frontLeftVisual, _frontLeftRotationOffset);
            SyncWheel(frontRightCollider, frontRightVisual, _frontRightRotationOffset);
            SyncWheel(rearLeftCollider, rearLeftVisual, _rearLeftRotationOffset);
            SyncWheel(rearRightCollider, rearRightVisual, _rearRightRotationOffset);
        }

        private static Quaternion WheelRotationOffset(WheelCollider collider, Transform visual)
        {
            if (collider == null || visual == null)
            {
                return Quaternion.identity;
            }
            return Quaternion.Inverse(collider.transform.rotation) * visual.rotation;
        }

        private static void SyncWheel(WheelCollider collider, Transform visual, Quaternion rotationOffset)
        {
            if (collider == null || visual == null)
            {
                return;
            }

            collider.GetWorldPose(out var position, out var rotation);
            visual.SetPositionAndRotation(position, rotation * rotationOffset);
        }

        private void HoldAtLaunch()
        {
            ResetWheelSpin();
            SpeedKmh = 0f;
            CurrentSteer = 0f;
            CurrentThrottle = 0f;
            CurrentBrake = 1f;
            _body.linearVelocity = Vector3.zero;
            _body.angularVelocity = Vector3.zero;
            _body.MovePosition(_spawnPosition);
            _body.MoveRotation(_spawnRotation);
        }

        private void ResetWheelSpin()
        {
            frontLeftCollider.steerAngle = frontRightCollider.steerAngle = 0f;
            frontLeftCollider.motorTorque = frontRightCollider.motorTorque = rearLeftCollider.motorTorque = rearRightCollider.motorTorque = 0f;
            // Vehicle swaps can change tire inertia by an order of magnitude.
            // Clear stored angular momentum while the chassis is held at its pose.
            frontLeftCollider.brakeTorque = frontRightCollider.brakeTorque = rearLeftCollider.brakeTorque = rearRightCollider.brakeTorque = 1000000f;
        }

        public SteeringFeel Steering { get; internal set; } = SteeringFeel.Normal;

        internal void CenterWheels()
        {
            CurrentSteer = _mobileSteer = 0f;
            frontLeftCollider.steerAngle = frontRightCollider.steerAngle = 0f;
        }

        private void AssistLowSpeedTurn(float steerAngle)
        {
            if (Mathf.Abs(steerAngle) < 0.5f || SpeedKmh >= 54f) return;
            var forwardSpeed = Vector3.Dot(_body.linearVelocity, transform.forward);
            if (Mathf.Abs(forwardSpeed) < 0.4f) return;
            if ((!frontLeftCollider.isGrounded && !frontRightCollider.isGrounded) ||
                (!rearLeftCollider.isGrounded && !rearRightCollider.isGrounded)) return;

            // Aim for the ground turn implied by the front wheels and actual wheelbase.
            // Signed speed naturally reverses the yaw when backing out of a turn.
            var axleSeparation = frontLeftCollider.transform.position - rearLeftCollider.transform.position;
            var wheelbase = Mathf.Max(1.5f, Vector3.Dot(axleSeparation, transform.forward));
            var targetYaw = forwardSpeed * Mathf.Tan(steerAngle * Mathf.Deg2Rad) / wheelbase;
            var actualYaw = Vector3.Dot(_body.angularVelocity, transform.up);
            var correction = Mathf.Clamp((targetYaw - actualYaw) * 3.6f, -2.4f, 2.4f);
            var assistance = 1f - Mathf.InverseLerp(22f, 54f, SpeedKmh);
            _body.AddTorque(transform.up * (correction * assistance), ForceMode.Acceleration);
        }

        public bool StuntFlight { get; set; }
        private Vector3 _approach;
        private float _steadyUntil;

        internal void RememberStraightApproach()
        {
            if (Mathf.Abs(CurrentSteer) > .05f || Time.fixedTime < _steadyUntil) return;
            _approach = Vector3.ProjectOnPlane(transform.forward, Vector3.up).normalized;
            _steadyUntil = Time.fixedTime + 1.45f;
        }

        // Dampen the steering kick of a square-on hit. A turn, lift or brake
        // immediately gives full control back, even mid-pileup.
        private void SteadyAfterImpact(float handbrake)
        {
            if (Mathf.Abs(CurrentSteer) > .05f || Mathf.Abs(CurrentThrottle) < .2f || CurrentBrake > .05f ||
                handbrake > .05f || StuntFlight || transform.up.y < .75f)
            {
                _steadyUntil = 0f;
                return;
            }
            var angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward, Vector3.up), _approach, Vector3.up);
            if (Mathf.Abs(angle) > 24f)
            {
                _steadyUntil = 0f;
                return;
            }
            var spin = _body.angularVelocity;
            var correction = Mathf.Clamp(angle * Mathf.Deg2Rad * 5f, -.55f, .55f);
            spin.y = Mathf.Lerp(spin.y, correction, 1f - Mathf.Exp(-16f * Time.fixedDeltaTime));
            _body.angularVelocity = spin;
        }

        private void ApplyStability(float speedLimit)
        {
            if (StuntFlight) return;
            var localVelocity = transform.InverseTransformDirection(_body.linearVelocity);
            localVelocity.x = Mathf.MoveTowards(localVelocity.x, 0f, lateralDamping * Time.fixedDeltaTime * Mathf.Max(1f, SpeedKmh / 35f));
            _body.linearVelocity = transform.TransformDirection(localVelocity);

            var upright = Vector3.Cross(transform.up, Vector3.up);
            _body.AddTorque(upright * uprightAssist, ForceMode.Acceleration);

            if (transform.position.y > 1.65f)
            {
                _body.AddForce(Vector3.down * 260f, ForceMode.Acceleration);
            }

            ClampVelocity(speedLimit);
        }

        private void ClampVelocity(float speedLimitKmh)
        {
            var limit = speedLimitKmh / 3.6f;
            if (_body.linearVelocity.magnitude > limit)
            {
                _body.linearVelocity = _body.linearVelocity.normalized * limit;
            }

            SpeedKmh = _body.linearVelocity.magnitude * 3.6f;
        }
    }
}
