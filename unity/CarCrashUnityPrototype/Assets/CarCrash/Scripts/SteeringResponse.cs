using UnityEngine;

namespace CarCrash
{
    public enum SteeringFeel { Soft, Normal, Sport }

    // Sensor samples arrive per frame. Wheel travel is limited separately on the
    // physics clock, including handoffs between tilt and the touch arrows.
    public sealed class SteeringResponse
    {
        private const float CalibrationSeconds = .35f;
        private const float DeadZoneDegrees = 3.5f;
        private float _sampleTime, _neutral, _angle, _missingTime;
        private const float HandoffSeconds = .22f;
        private float _previous, _older, _handoff, _arrow;
        private bool _touching;

        public float Tilt { get; private set; }
        public bool Calibrating => _sampleTime < CalibrationSeconds;
        public bool SignalLost => _missingTime >= .12f;

        public void Center()
        {
            _sampleTime = _neutral = _angle = _missingTime = _previous = _older = Tilt = 0f;
            _handoff = 0f;
            _touching = false;
        }

        public void Sample(Vector3 gravity, float elapsed, SteeringFeel feel)
        {
            // Dropped frames and bumps must not move the wheel to full lock.
            if (!float.IsFinite(elapsed) || elapsed <= 0f) return;
            var magnitude = gravity.magnitude;
            if (!float.IsFinite(magnitude) || magnitude < .72f || magnitude > 1.28f)
            {
                _missingTime += elapsed;
                if (SignalLost)
                {
                    if (Calibrating) _sampleTime = 0f;
                    Tilt = 0f;
                    _angle = _previous = _older = _neutral;
                }
                return;
            }
            _missingTime = 0f;
            float dt = Mathf.Clamp(elapsed, 0f, .05f);
            // A wheel turn on a partly reclined phone produces less sideways
            // gravity. Use screen-plane roll, fading to side tilt for a flat
            // phone where roll becomes undefined and amplifies sensor noise.
            float bank = Mathf.Asin(Mathf.Clamp(gravity.x / magnitude, -1f, 1f)) * Mathf.Rad2Deg;
            float roll = Mathf.Atan2(gravity.x, Mathf.Abs(gravity.y)) * Mathf.Rad2Deg;
            float pitch = Mathf.Abs(gravity.z) / magnitude;
            float degrees = Mathf.Lerp(roll, bank, Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.65f, .91f, pitch)));
            if (Calibrating)
            {
                if (Mathf.Abs(degrees - _neutral) > 4f) _sampleTime = 0f;
                _sampleTime += dt;
                _neutral += (degrees - _neutral) * (dt / _sampleTime);
                _angle = _previous = _older = _neutral;
                return;
            }

            // A single anomalous sample can still have a valid gravity magnitude.
            var median = Mathf.Clamp(degrees, Mathf.Min(_previous, _older), Mathf.Max(_previous, _older));
            _older = _previous;
            _previous = degrees;
            // Smooth small changes more than deliberate countersteering.
            var delta = median - _angle;
            var rate = Mathf.Lerp(11f, 23f, Mathf.InverseLerp(2f, 14f, Mathf.Abs(delta)));
            // Settle on neutral sooner than a held turn. Otherwise a small
            // correction keeps pulling for several frames after straightening.
            if (Mathf.Abs(median - _neutral) <= DeadZoneDegrees) rate = 27f;
            _angle += Mathf.Clamp(delta, -18f, 18f) * (1f - Mathf.Exp(-rate * dt));
            var offset = _angle - _neutral;
            var lockAngle = feel == SteeringFeel.Soft ? 37f : feel == SteeringFeel.Sport ? 25f : 31f;
            var range = Mathf.InverseLerp(DeadZoneDegrees, lockAngle, Mathf.Abs(offset));
            Tilt = Mathf.Sign(offset) * range * (.48f + .52f * range);
        }

        public float Resolve(bool left, bool right, float dt)
        {
            if (left || right)
            {
                _touching = true;
                _arrow = left == right ? 0f : left ? -1f : 1f;
                return _arrow;
            }
            // An arrow may be correcting an unintended tilt. Let the player
            // straighten their grip before a held tilt steers the car again.
            if (_touching)
            {
                _touching = false;
                _handoff = _arrow * Tilt > 0f ? 0f : HandoffSeconds;
            }
            if (_handoff <= 0f) return Tilt;
            var weight = Mathf.SmoothStep(0f, 1f, 1f - _handoff / HandoffSeconds);
            _handoff = Mathf.Max(0f, _handoff - dt);
            return Tilt * weight;
        }

        public static float Step(float current, float target, float speedKmh, float dt, SteeringFeel feel)
        {
            // A negative MoveTowards step pushes the wheel away from centre,
            // even with both the steering command and the current angle at zero.
            if (!float.IsFinite(dt) || dt <= 0f) return current;
            // Unwind promptly when released. On a reversal, only the time left
            // after crossing centre can be spent turning the opposite way.
            const float returnRate = 8f;
            if (current * target < 0f)
            {
                var toCenter = Mathf.Abs(current) / returnRate;
                if (dt <= toCenter) return Mathf.MoveTowards(current, 0f, returnRate * dt);
                current = 0f;
                dt -= toCenter;
            }
            var response = feel == SteeringFeel.Soft ? .78f : feel == SteeringFeel.Sport ? 1.28f : 1f;
            var turnRate = Mathf.Lerp(5.5f, 4.1f, Mathf.InverseLerp(18f, 120f, speedKmh)) * response;
            var rate = Mathf.Abs(target) < Mathf.Abs(current) ? returnRate : turnRate;
            return Mathf.MoveTowards(current, target, rate * dt);
        }

        public static float WheelFraction(float command, float speedKmh)
        {
            // Keep tight parking turns and reverse control. At highway speed
            // a short tap trims the line without throwing the car across it.
            var speed = Mathf.InverseLerp(15f, 130f, speedKmh);
            var travel = Mathf.SmoothStep(1.22f, .43f, speed);
            var initialGain = Mathf.Lerp(.84f, .50f, speed);
            return command * Mathf.Lerp(initialGain, 1f, Mathf.Abs(command)) * travel;
        }

        // Radians per second squared. Let go of the old turn as soon as the
        // driver lifts or reverses, while the wheels are still unwinding.
        public static float YawAcceleration(float command, float input, float wheelDegrees,
            float forwardSpeed, float wheelbase, float yawRate)
        {
            var unwinding = command * input <= 0f;
            var target = 0f;
            if (!unwinding)
            {
                // Signed bicycle model for close turns and reversing. At speed,
                // bound lateral acceleration (speed * yaw rate) by stick travel
                // so a small correction never requests a full corner.
                var geometric = forwardSpeed * Mathf.Tan(wheelDegrees * Mathf.Deg2Rad) / Mathf.Max(1.5f, wheelbase);
                var limit = 24f * Mathf.Abs(command) / Mathf.Max(14f, Mathf.Abs(forwardSpeed));
                target = Mathf.Clamp(geometric, -limit, limit);
            }
            var gain = unwinding || yawRate * target < 0f ? 9f : 5f;
            return Mathf.Clamp((target - yawRate) * gain, -4f, 4f);
        }
    }
}
