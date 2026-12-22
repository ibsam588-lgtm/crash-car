using UnityEngine;

namespace CarCrash
{
    // A non-contact car. Neither recovery, checkpoint triggers nor collision scoring
    // should see the rivals, which have no physics simulation of their own.
    internal sealed class CompetitionCar
    {
        public Transform Root { get; }
        private readonly VehicleDetailKit _details;
        private readonly Transform[] _wheels = new Transform[4];
        private readonly Quaternion[] _rest = new Quaternion[4];
        private readonly float _radius;
        private float _spin, _speed;

        public CompetitionCar(GarageVehicle spec, string name, Color paint)
        {
            Root = new GameObject(name).transform;
            _radius = Mathf.Max(.15f, spec.wheelRadius);
            var shell = Object.Instantiate(spec.visualPrefab, Root, false);
            if (spec.premium) shell.AddComponent<PremiumVehicleMaterials>().Fit(spec);
            foreach (var collider in shell.GetComponentsInChildren<Collider>(true)) collider.enabled = false;
            foreach (var child in shell.GetComponentsInChildren<Transform>(true))
            {
                if (child.name.StartsWith("Damage_Windshield_Crack", System.StringComparison.Ordinal))
                    child.gameObject.SetActive(false);
                var index = child.name switch
                {
                    "Wheel_FL" => 0, "Wheel_FR" => 1, "Wheel_RL" => 2, "Wheel_RR" => 3, _ => -1
                };
                if (index < 0) continue;
                _wheels[index] = child;
                _rest[index] = child.localRotation;
            }
            _details = shell.AddComponent<VehicleDetailKit>();
            _details.Fit(Root, spec);
            shell.SetActive(false);
            shell.AddComponent<TrafficLivery>().paint = paint;
            shell.SetActive(true);
            if (spec.id is "roadbreaker" or "police" or "suv" or "apex")
                VehicleCabinOccupant.InstallTraffic(Root, Vector3.forward, spec.id == "police" ? 1350f : spec.mass);
            else
                VehicleCabinOccupant.InstallPlayer(Root, spec.id);
            if (spec.premium && Root.Find("Cabin driver") is { } driver) driver.localPosition = spec.driverHead;
        }

        public void Move(Vector3 position, Quaternion rotation, float metersPerSecond, float dt)
        {
            Root.SetPositionAndRotation(position, rotation);
            _spin = (_spin - metersPerSecond * dt * Mathf.Rad2Deg / _radius) % 360f;
            var roll = Quaternion.Euler(_spin, 0f, 0f);
            for (var i = 0; i < _wheels.Length; i++)
                if (_wheels[i] != null) _wheels[i].localRotation = _rest[i] * roll;
            _details.SetSignals(metersPerSecond < _speed - .02f, false);
            _details.FlashPatrolLamps();
            _speed = metersPerSecond;
        }
    }

    internal sealed partial class VehicleDetailKit
    {
        // Patrol NPCs use the same fitted lenses as the player's Interceptor
        // without attaching a second input controller or wheel physics.
        internal void FlashPatrolLamps()
        {
            if (_patrolLamps.Count == 0) return;
            var phase = Mathf.FloorToInt(Time.time * 5f) % 2;
            if (phase == _patrolPhase) return;
            _patrolPhase = phase;
            _lampBlock.Clear();
            for (var i = 0; i < _patrolLamps.Count; i++)
            {
                var (renderer, glow) = _patrolLamps[i];
                _lampBlock.SetColor("_EmissionColor", glow * (phase == i ? 3f : .15f));
                renderer.SetPropertyBlock(_lampBlock);
            }
        }
    }
}
