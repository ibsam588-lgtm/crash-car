using UnityEngine;

namespace CarCrash
{
    // The seated mesh has a head-centred origin. Rotate around the lower torso
    // so the driver leans within the seat without pulling hands off the wheel.
    internal sealed class DriverPosture : MonoBehaviour
    {
        private Rigidbody _car;
        private ArcadeVehicleController _controls;
        private Vector3 _rest, _previousVelocity, _lean, _rate;
        private Quaternion _pose;
        private bool _hasSample;
        private static readonly Vector3 Pivot = new(0, -.39f, .09f);

        internal void Bind(Transform car, bool traffic)
        {
            _car = car.GetComponent<Rigidbody>();
            if (!traffic) _controls = car.GetComponent<ArcadeVehicleController>();
            enabled = _car != null;
        }

        private void Start() => ResetPose();

        internal void ResetPose()
        {
            _rest = transform.localPosition;
            _pose = transform.localRotation;
            _lean = _rate = Vector3.zero;
            _hasSample = false;
        }

        private void OnDisable() => _hasSample = false;

        private void LateUpdate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f || _car == null) return;
            var v = _car.linearVelocity;
            var acceleration = _hasSample ? Quaternion.Inverse(_car.rotation * _pose) * ((v - _previousVelocity) / dt) : Vector3.zero;
            _hasSample = true;
            _previousVelocity = v;
            var steer = _controls == null ? 0f : _controls.CurrentSteer;
            var target = new Vector3(Mathf.Clamp(-acceleration.z * .14f, -1.7f, 4.5f),
                steer * 4.1f, Mathf.Clamp(acceleration.x * .18f, -3f, 3f));
            _lean = Vector3.SmoothDamp(_lean, target, ref _rate, .16f, 28f, dt);
            var rotation = Quaternion.Euler(_lean);
            transform.SetLocalPositionAndRotation(_rest + _pose * (Pivot - rotation * Pivot), _pose * rotation);
        }
    }
}
