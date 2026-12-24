using System.Collections.Generic;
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
        private readonly List<Material> _lenses = new();
        private static readonly int Emission = Shader.PropertyToID("_EmissionColor");
        private int _rearState = -1;
        public bool HasRearLights => _lenses.Count != 0;
        private Material _letters, _enamel;
        private Mesh _backing;
        private TrafficCrashVisual _damage;
        private GameObject _plate;
        private float _nextDistanceCheck;

        private void Awake()
        {
            _body = GetComponent<Rigidbody>();
            _mover = GetComponent<MovingTrafficObstacle>();
            if (_mover != null)
            {
                InstallLamps();
                if (HasRearLights) InstallPlate();
            }
            _baseRotations = new Quaternion[wheels.Length];
            for (var i = 0; i < wheels.Length; i++)
            {
                _baseRotations[i] = wheels[i] != null ? wheels[i].localRotation : Quaternion.identity;
            }
        }

        private void InstallLamps()
        {
            // Imported vehicles share materials with the showroom. Only change
            // the actual rear-lens slots of this car, never the paint or glass.
            foreach (var panel in GetComponentsInChildren<MeshRenderer>(true))
            {
                var slots = panel.sharedMaterials;
                bool changed = false;
                for (int i = 0; i < slots.Length; i++)
                {
                    var source = slots[i];
                    if (source == null || !source.name.Contains("Taillamp") || !source.HasProperty(Emission)) continue;
                    var lens = new Material(source);
                    lens.EnableKeyword("_EMISSION");
                    _lenses.Add(lens);
                    slots[i] = lens;
                    changed = true;
                }
                if (changed) panel.sharedMaterials = slots;
            }
            UpdateLights();
        }

        private void InstallPlate()
        {
            // The four traffic bodies use the garage meshes. Use their measured
            // plate recesses, including coupes facing backwards on the root.
            var position = _body.mass switch
            {
                1380f => new Vector3(0,.628f,-2.062f),
                1510f => new Vector3(0,.697f,-1.84f),
                1900f => new Vector3(0,.689f,-2.26f),
                2350f => new Vector3(0,.807f,-2.716f),
                _ => Vector3.zero
            };
            if (position == Vector3.zero) return;
            _damage = GetComponent<TrafficCrashVisual>();
            uint number = 7;
            foreach (char c in name) number = unchecked(number*31u+c);
            var font = Resources.Load<Font>("Fonts/Inter-SemiBold");
            if (font == null) return;
            _plate = new GameObject("Elysian registration", typeof(TextMesh));
            _letters = CitySignFont.CreateWorldMaterial(font, _plate);
            if (_letters == null) { Destroy(_plate); return; }
            var text = _plate.GetComponent<TextMesh>();
            text.font = font;
            text.anchor = TextAnchor.MiddleCenter;
            text.fontSize = 48;
            text.characterSize = .05f;
            text.color = new Color(.01f,.027f,.032f);
            text.text = $"EL  {number%1000:000}";
            var renderer = text.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _letters;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            var size = renderer.bounds.size;
            var rotation = _mover.velocity.sqrMagnitude > .01f ?
                Quaternion.LookRotation(_mover.velocity.normalized) : transform.rotation;
            _plate.transform.SetParent(transform,false);
            float height = _body.mass == 2350f ? .078f : .092f;
            _plate.transform.localScale = Vector3.one * Mathf.Min(.329f/Mathf.Max(size.x,.01f),height/Mathf.Max(size.y,.01f));
            _plate.transform.SetPositionAndRotation(transform.position+rotation*(position+Vector3.back*.012f),rotation);
            // The coupe has only a painted recess. Add a physical plate behind
            // the letters so they stay legible on every paint finish.
            if (_body.mass == 1380f)
            {
                var board = new GameObject("Plate backing",typeof(MeshFilter),typeof(MeshRenderer));
                board.transform.SetParent(_plate.transform,false);
                board.transform.localScale = Vector3.one / _plate.transform.localScale.x;
                board.transform.localPosition = Vector3.forward * (.005f / _plate.transform.localScale.x);
                _backing = new Mesh
                {
                    name = "Coupe registration backing",
                    vertices = new[] {new Vector3(-.219f,-.052f),new Vector3(-.219f,.052f),
                        new Vector3(.219f,.052f),new Vector3(.219f,-.052f)},
                    triangles = new[] {0,1,2,0,2,3}
                };
                _backing.RecalculateNormals();
                board.GetComponent<MeshFilter>().sharedMesh = _backing;
                _enamel = new Material(_lenses[0].shader) { color = new Color(.9f,.88f,.78f) };
                board.GetComponent<MeshRenderer>().sharedMaterial = _enamel;
            }
        }

        private void OnDestroy()
        {
            foreach (var lens in _lenses) Destroy(lens);
            if (_letters != null) Destroy(_letters);
            if (_backing != null) Destroy(_backing);
            if (_enamel != null) Destroy(_enamel);
        }

        private void UpdateLights()
        {
            if (_plate != null && _mover.observer != null && Time.time >= _nextDistanceCheck)
            {
                _nextDistanceCheck = Time.time + .24f;
                bool near = (_damage == null || !_damage.IsCrushed) &&
                    (transform.position - _mover.observer.position).sqrMagnitude < 40f*40f;
                if (_plate.activeSelf != near) _plate.SetActive(near);
            }
            // Pulse the rear hazards of a wreck. Cars merely nudged out of
            // their lane keep a steady stop lamp until they resume cruising.
            bool hazard = _mover.IsReleased && !_mover.Nudged;
            int state = hazard ? (Mathf.Repeat(Time.time,.83f) < .38f ? 2 : 0) :
                (_mover.Braking || _mover.Nudged ? 1 : 0);
            if (state == _rearState) return;
            _rearState = state;
            var color = state switch
            {
                2 => new Color(2.1f,.31f,.008f),
                1 => new Color(2.7f,.034f,.008f),
                _ => new Color(.125f,.002f,.001f)
            };
            foreach (var lens in _lenses) lens.SetColor(Emission, color);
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
            if (_mover != null && HasRearLights) UpdateLights();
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
