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
        private float _previous, _older;

        public float Tilt { get; private set; }
        public bool Calibrating => _sampleTime < CalibrationSeconds;

        public void Center()
        {
            _sampleTime = _neutral = _angle = _missingTime = _previous = _older = Tilt = 0f;
        }

        public void Sample(Vector3 gravity, float elapsed, SteeringFeel feel)
        {
            // Dropped frames and bumps must not move the wheel to full lock.
            var magnitude = gravity.magnitude;
            if (!float.IsFinite(magnitude) || magnitude < .72f || magnitude > 1.28f)
            {
                _missingTime += elapsed;
                if (_missingTime >= .12f)
                {
                    Tilt = 0f;
                    _angle = _previous = _older = _neutral;
                }
                return;
            }
            _missingTime = 0f;
            float dt = Mathf.Clamp(elapsed, 0f, .05f);
            if (dt <= 0f) return;

            // Work in degrees relative to the user's grip, so the same physical
            // rotation in either direction produces the same command.
            var degrees = Mathf.Asin(Mathf.Clamp(gravity.x / magnitude, -1f, 1f)) * Mathf.Rad2Deg;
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
            _angle += Mathf.Clamp(delta, -18f, 18f) * (1f - Mathf.Exp(-rate * dt));
            var offset = _angle - _neutral;
            var lockAngle = feel == SteeringFeel.Soft ? 37f : feel == SteeringFeel.Sport ? 25f : 31f;
            var range = Mathf.InverseLerp(DeadZoneDegrees, lockAngle, Mathf.Abs(offset));
            Tilt = Mathf.Sign(offset) * range * (.48f + .52f * range);
        }

        public static float Step(float current, float target, float speedKmh, float dt, SteeringFeel feel)
        {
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
            var turnRate = Mathf.Lerp(4.4f, 2.65f, Mathf.InverseLerp(18f, 120f, speedKmh)) * response;
            var rate = Mathf.Abs(target) < Mathf.Abs(current) ? returnRate : turnRate;
            return Mathf.MoveTowards(current, target, rate * dt);
        }

        public static float WheelFraction(float command, float speedKmh)
        {
            // Keep tight parking turns and reverse control. At highway speed
            // a short tap trims the line without throwing the car across it.
            var speed = Mathf.InverseLerp(15f, 130f, speedKmh);
            var travel = Mathf.SmoothStep(1.22f, .38f, speed);
            var initialGain = Mathf.Lerp(.84f, .46f, speed);
            return command * Mathf.Lerp(initialGain, 1f, Mathf.Abs(command)) * travel;
        }
    }
}
