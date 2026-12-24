using UnityEngine;

namespace CarCrash
{
    public sealed class TrafficWheelAnimator : MonoBehaviour
    {
        public Transform[] wheels = System.Array.Empty<Transform>();
        public float speedMetersPerSecond = 6f;
        public float wheelRadius = 0.38f;

        private float _spin;
        private Rigidbody _body;
        private MovingTrafficObstacle _mover;
        private VehicleImpactEffects _driverEffects;
        private TireTrails.Contact _left, _right;
        private Quaternion[] _baseRotations = System.Array.Empty<Quaternion>();

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _mover = GetComponent<MovingTrafficObstacle>();
            _baseRotations = new Quaternion[wheels.Length];
            for (var i = 0; i < wheels.Length; i++)
            {
                _baseRotations[i] = wheels[i] != null ? wheels[i].localRotation : Quaternion.identity;
            }
        }

        private void FixedUpdate()
        {
            if (_mover == null || !_mover.IsReleased || _mover.Nudged || _mover.observer == null ||
                wheels.Length < 4 || _body.linearVelocity.sqrMagnitude < 4f || transform.up.y < .8f)
            {
                _left = _right = default;
                return;
            }
            if (_driverEffects == null) _driverEffects = _mover.observer.GetComponent<VehicleImpactEffects>();
            if (_driverEffects == null || _driverEffects.Trails == null) return;
            _driverEffects.Trails.SampleSkid(ref _left, wheels[2], wheelRadius, _body);
            _driverEffects.Trails.SampleSkid(ref _right, wheels[3], wheelRadius, _body);
        }

        private void Update()
        {
            if (Time.timeScale <= 0f) return;
            var currentSpeed = _body != null && !_body.isKinematic
                ? Vector3.Dot(_body.linearVelocity, transform.forward)
                : _mover != null ? _mover.CurrentCruiseSpeed : speedMetersPerSecond;
            var angularDegrees = Mathf.Rad2Deg * currentSpeed / Mathf.Max(0.05f, wheelRadius);
            _spin -= angularDegrees * Time.deltaTime;
            for (var i = 0; i < wheels.Length; i++)
            {
                if (wheels[i] != null)
                {
                    wheels[i].localRotation = _baseRotations[i] * Quaternion.Euler(_spin, 0f, 0f);
                }
            }
        }
    }
}
