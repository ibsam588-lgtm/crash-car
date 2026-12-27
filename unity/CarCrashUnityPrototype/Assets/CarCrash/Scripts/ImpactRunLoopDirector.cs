using UnityEngine;

namespace CarCrash
{
    public sealed class ImpactRunLoopDirector : MonoBehaviour
    {
        public ArcadeVehicleController vehicle;
        public Transform player;
        public Rigidbody playerBody;
        public bool RecoverySuggested { get; private set; }
        private Vector3 _lastPosition;
        private float _blockedSeconds;

        private void LateUpdate()
        {
            if (player == null) return;
            var position = player.position;
            if (vehicle != null && vehicle.StuntFlight)
            {
                _lastPosition = position;
                _blockedSeconds = 0f;
                RecoverySuggested = false;
                return;
            }
            var trying=vehicle!=null&&Mathf.Abs(vehicle.CurrentThrottle)>.2f&&vehicle.CurrentBrake<.1f;
            var travel=Vector3.Distance(position,_lastPosition);
            _blockedSeconds=Time.timeScale>0&&trying&&travel<.35f*Time.deltaTime ? _blockedSeconds+Time.deltaTime : Mathf.Max(0,_blockedSeconds-Time.deltaTime*2f);
            _lastPosition=position;
            RecoverySuggested=position.y < -2f||Vector3.Dot(player.up,Vector3.up)<.3f||!CityRoadNetwork.InsideWorld(position)||_blockedSeconds>2.5f;
        }

        // There are no automatic shot-boundary resets. Recovery is an explicit
        // player action and keeps the current score and elapsed driving time.
        public void RecoverVehicle()
        {
            if (vehicle == null || player == null) return;
            CityRoadNetwork.NearestRoadPose(player.position, player.forward, out var position, out var rotation);
            // The access road also serves the beach and marina. Give it the same
            // clearance checks, then fall back to the grid if the apron is blocked.
            if (Mathf.Abs(position.x - CityRoadNetwork.CoastX) < 3f && Mathf.Abs((rotation * Vector3.forward).z) > .9f)
            {
                if (TryAlongRoad(position, rotation, true)) return;
                CityRoadNetwork.NearestRoadPose(player.position, player.forward, out position, out rotation, false);
            }
            if (!TryAlongRoad(position, rotation, false)) RecoverySuggested = true;
        }

        private bool TryAlongRoad(Vector3 roadPosition, Quaternion rotation, bool coastal)
        {
            for (var attempt = 0; attempt < (coastal ? 7 : 32); attempt++)
            {
                var offset = attempt == 0 ? 0 : ((attempt + 1) / 2) * 6f * (attempt % 2 == 0 ? 1f : -1f);
                var position = roadPosition + rotation * Vector3.forward * offset;
                if (coastal && (position.z < CityRoadNetwork.CoastStart + 5 || position.z > CityRoadNetwork.CoastEnd - 5)) continue;
                if (!CityRoadNetwork.InsideWorld(position,12f)) continue;
                if (TryRecover(position, rotation)) return true;
            }
            return false;
        }

        public bool RecoverFromCheckpoint(Vector3 position, Quaternion rotation)
        {
            var right = rotation * Vector3.right;
            foreach (var side in new[] { 0f, -2.5f, 2.5f, -4.5f, 4.5f })
                if (TryRecover(position + right * side, rotation)) return true;
            RecoverySuggested = true;
            return false;
        }

        private bool TryRecover(Vector3 position, Quaternion rotation)
        {
            var chassis = vehicle.GetComponent<BoxCollider>();
            var halfSize = chassis.size * .5f + new Vector3(.3f, .08f, .6f);
            foreach (var collider in Physics.OverlapBox(position + rotation * chassis.center, halfSize, rotation, ~0, QueryTriggerInteraction.Ignore))
                if (collider.attachedRigidbody != playerBody && collider.bounds.max.y > position.y + .28f) return false;
            vehicle.RecoverAt(position, rotation);
            RecoverySuggested = false;
            _blockedSeconds = 0f;
            _lastPosition = position;
            return true;
        }
    }
}
