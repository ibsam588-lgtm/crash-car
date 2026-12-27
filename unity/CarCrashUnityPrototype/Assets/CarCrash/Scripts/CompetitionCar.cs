using UnityEngine;

namespace CarCrash
{
    // Race rivals use the visual shell alone. Only pursuit units get a traffic
    // hull so a chase can use the same crash response as a civilian vehicle.
    internal sealed class CompetitionCar
    {
        public Transform Root { get; }
        public MovingTrafficObstacle PatrolBody { get; private set; }
        private readonly VehicleDetailKit _details;
        private readonly Transform[] _wheels = new Transform[4];
        private readonly Quaternion[] _rest = new Quaternion[4];
        private readonly float _radius;
        private float _spin, _speed;

        public CompetitionCar(GarageVehicle spec, string name, Color paint, Transform racingAgainst = null)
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
            if (racingAgainst != null)
                Root.gameObject.AddComponent<RivalGhost>().Initialize(racingAgainst, spec.size, paint);
        }

        public void FitPatrol(GarageVehicle spec, CrashScoring scoring, bool heavy)
        {
            if (heavy) _details.AddPatrolEquipment(spec);
            var hull = Root.gameObject.AddComponent<BoxCollider>();
            var size = spec.colliderSize;
            var center = spec.colliderCenter;
            var clearance = Mathf.Max(0f, center.y - size.y * .5f);
            hull.center = center - Vector3.up * (.5f * clearance);
            hull.size = size + Vector3.up * clearance;
            var body = Root.gameObject.AddComponent<Rigidbody>();
            body.mass = heavy ? Mathf.Max(2400f, spec.mass) : spec.mass;
            body.centerOfMass = new Vector3(0, hull.center.y * .63f, 0);
            body.angularDamping = 1.8f;
            body.linearDamping = .38f;
            PatrolBody = Root.gameObject.AddComponent<MovingTrafficObstacle>();
            var damage = Root.gameObject.AddComponent<TrafficCrashVisual>();
            damage.visualRoot = _details.transform;
            var target = Root.gameObject.AddComponent<TrafficImpactTarget>();
            target.visualRoot = _details.transform;
            target.scoring = scoring;
        }

        public void Move(Vector3 position, Quaternion rotation, float metersPerSecond, float dt)
        {
            Root.SetPositionAndRotation(position, rotation);
            Animate(metersPerSecond, dt);
        }

        public void Animate(float metersPerSecond, float dt)
        {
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
        internal void AddPatrolEquipment(GarageVehicle spec)
        {
            var armor = Paint("Patrol armor", new Color(.043f,.057f,.08f), .58f, .42f);
            FitPolice(spec, armor);
            var nose = spec.size.z * .5f;
            Part("Reinforced patrol grille", new Vector3(0,.74f,nose+.038f),
                new Vector3(spec.size.x * .72f, .083f, .1f), armor);
            foreach (var side in new[] { -1f, 1f })
                Part("Door protection", new Vector3(side * spec.size.x * .49f, .475f, 0),
                    new Vector3(.048f,.11f,spec.size.z*.52f), armor);
        }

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
