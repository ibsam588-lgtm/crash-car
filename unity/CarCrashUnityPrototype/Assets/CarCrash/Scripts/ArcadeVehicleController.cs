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
        internal bool OnRoad => !StuntFlight && (frontLeftCollider.isGrounded || frontRightCollider.isGrounded ||
            rearLeftCollider.isGrounded || rearRightCollider.isGrounded);
        public float CurrentBrake { get; private set; }
        public bool BoostActive => _boostTimer > 0f;
        public float BoostCharge { get; private set; } = 1f;
        public bool LaunchReady => Time.time >= _launchAt;

        private Rigidbody _body;
        private CrashScoring _condition;
        private float _mobileSteer;
        private float _mobileThrottle;
        private float _mobileBrake;
        private bool _useMobileInput;
        private float _boostTimer;
        private float _launchAt;
        private float _wheelResetUntil;
        private float _steeringResumeAt;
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
            _condition = GetComponent<CrashScoring>();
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
            _steeringResumeAt = 0f;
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

            // Collision callbacks see the solver's kick. Keep the approach from
            // the start of this step, before contact or render interpolation.
            _incomingRotation = _body.rotation;
            _incomingPosition = _body.position;
            if (Mathf.Abs(steer) > .05f) _steadyUntil = 0f;
            // Crash slow motion changes both clocks inside the contact callback.
            // Derive one unscaled step from the current pair instead of sampling
            // across the change, which can give a negative delta or a large spike.
            float steeringStep = Time.timeScale > 0f ? Mathf.Min(.04f, Time.fixedDeltaTime / Time.timeScale) : 0f;
            CurrentSteer = SteeringResponse.Step(CurrentSteer, steer, SpeedKmh, steeringStep, Steering);
            CurrentThrottle = throttle;
            CurrentBrake = brake;

            // Heavy damage reduces forward power without snapping velocity down on impact.
            // Keep steering, braking and reverse at full strength to get out of a pileup.
            var loss = _condition != null && throttle > 0f ? _condition.PowerLoss : 0f;
            var speedLimit = throttle < 0f ? reverseSpeedKmh : _boostTimer > 0f ? maxSpeedKmh * 1.10f : maxSpeedKmh;
            var driveLimit = speedLimit * (1f - .75f * loss);
            var torqueFalloff = (1f - loss) * (1f - Mathf.InverseLerp(driveLimit * .82f, driveLimit, SpeedKmh));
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
            var steeringGrip = 0f;
            if (!StuntFlight && brake < 0.05f && handbrake < 0.05f && Time.fixedTime >= _steadyUntil)
                steeringGrip = AssistGroundSteering(steer, steerAngle);

            frontLeftCollider.motorTorque = frontRightCollider.motorTorque = allWheelDrive ? torque*.5f : 0f;
            rearLeftCollider.motorTorque = rearRightCollider.motorTorque = allWheelDrive ? torque*.5f : torque;

            var wheelBrake = brake * brakeTorque + handbrake * handbrakeTorque;
            frontLeftCollider.brakeTorque = brake * brakeTorque;
            frontRightCollider.brakeTorque = brake * brakeTorque;
            rearLeftCollider.brakeTorque = wheelBrake;
            rearRightCollider.brakeTorque = wheelBrake;

            if (!StuntFlight) _body.AddForce(-transform.up * downforce * _body.linearVelocity.magnitude, ForceMode.Force);
            ApplyStability(speedLimit, steeringGrip);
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

        internal bool OnGarageStand { get; set; }

        private void SyncWheel(WheelCollider collider, Transform visual, Quaternion rotationOffset)
        {
            if (collider == null || visual == null)
            {
                return;
            }

            // The showroom has no physical floor. Use the model hub positions
            // there so the suspension doesn't hang down at full extension.
            if (OnGarageStand)
            {
                var hub = collider.transform;
                visual.SetPositionAndRotation(hub.position, hub.rotation * rotationOffset);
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

        private void OnCollisionEnter(Collision collision)
        {
            // Let a hit deflect the car before traction and steering help return.
            if (collision.impulse.magnitude > _body.mass * 1.5f)
                _steeringResumeAt = Time.fixedTime + .24f;
        }

        private float AssistGroundSteering(float input, float steerAngle)
        {
            if (Time.fixedTime < _steeringResumeAt || transform.up.y < .75f) return 0f;
            var forwardSpeed = Vector3.Dot(_body.linearVelocity, transform.forward);
            if (Mathf.Abs(forwardSpeed) < 0.4f) return 0f;
            if ((!frontLeftCollider.isGrounded && !frontRightCollider.isGrounded) ||
                (!rearLeftCollider.isGrounded && !rearRightCollider.isGrounded)) return 0f;

            var axleSeparation = frontLeftCollider.transform.position - rearLeftCollider.transform.position;
            var wheelbase = Vector3.Dot(axleSeparation, transform.forward);
            var actualYaw = Vector3.Dot(_body.angularVelocity, transform.up);
            var correction = SteeringResponse.YawAcceleration(CurrentSteer, input, steerAngle,
                forwardSpeed, wheelbase, actualYaw);
            var assistance = Mathf.Clamp01((Time.fixedTime - _steeringResumeAt) / .25f);
            _body.AddTorque(transform.up * (correction * assistance), ForceMode.Acceleration);
            // Extra sideways grip catches a slide fastest on release.
            return assistance * Mathf.Lerp(.5f, .2f, Mathf.Abs(input));
        }

        public bool StuntFlight { get; set; }
        private Vector3 _approach, _impactOrigin, _incomingPosition;
        private Quaternion _incomingRotation;
        private float _steadyUntil;

        internal void RememberStraightApproach()
        {
            if (Mathf.Abs(CurrentSteer) > .05f || Time.fixedTime < _steadyUntil) return;
            _approach = Vector3.ProjectOnPlane(_incomingRotation * Vector3.forward, Vector3.up).normalized;
            _impactOrigin = _incomingPosition;
            _steadyUntil = Time.fixedTime + 1.85f;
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
            var angle = Vector3.SignedAngle(Vector3.ProjectOnPlane(_body.rotation * Vector3.forward, Vector3.up), _approach, Vector3.up);
            if (Mathf.Abs(angle) > 24f)
            {
                _steadyUntil = 0f;
                return;
            }
            // Tyres settle the lateral impulse separately from yaw. Damping yaw
            // alone can leave a straight car sliding toward the next kerb.
            var right = Vector3.Cross(Vector3.up, _approach);
            var slip = Vector3.Dot(_body.linearVelocity, right);
            var drift = Vector3.Dot(_body.position - _impactOrigin, right);
            var grip = Mathf.Clamp(-8f * slip - 5f * drift, -12f, 12f);
            _body.AddForce(right * grip, ForceMode.Acceleration);
            var spin = _body.angularVelocity;
            var correction = Mathf.Clamp(angle * Mathf.Deg2Rad * 7f, -.65f, .65f);
            spin.y = Mathf.Lerp(spin.y, correction, 1f - Mathf.Exp(-23f * Time.fixedDeltaTime));
            _body.angularVelocity = spin;
        }

        private void ApplyStability(float speedLimit, float steeringGrip)
        {
            if (StuntFlight) return;
            var localVelocity = transform.InverseTransformDirection(_body.linearVelocity);
            var grip = lateralDamping * (1f + steeringGrip) * Mathf.Max(1f, SpeedKmh / 35f);
            localVelocity.x = Mathf.MoveTowards(localVelocity.x, 0f, grip * Time.fixedDeltaTime);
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
