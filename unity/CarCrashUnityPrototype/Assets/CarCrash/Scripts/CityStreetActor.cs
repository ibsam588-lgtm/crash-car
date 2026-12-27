using UnityEngine;

namespace CarCrash
{
    public sealed class CityStreetActor : MonoBehaviour
    {
        public AnimationClip poseClip;
        public Transform player;
        public CityBuildingProfile shop;
        public Vector3 escapePoint;
        public Transform[] performanceProps;
        public bool IsFleeing => _waypoint >= 0 && _waypoint < _escapeRoute.Length;
        public bool HasEvacuated => _waypoint >= 0 && _waypoint == _escapeRoute.Length;

        private Renderer[] _renderers;
        private PedestrianGait _gait;
        private PedestrianAppearance _appearance;
        private Rigidbody _car;
        private Vector3[] _escapeRoute = System.Array.Empty<Vector3>();
        private int _waypoint = -1;
        private float _next, _fleeSpeed;
        private bool IsPerformer => performanceProps != null && performanceProps.Length > 0;
        // Performers and shop occupants deliberately have no physics hull.
        // Let walkers leave space for them without adding invisible car barriers.
        private static readonly System.Collections.Generic.List<CityStreetActor> Sidewalk = new();

        private void OnDestroy() => Sidewalk.Remove(this);

        internal static bool TryFindOnWalk(Vector3 origin, float heading, out Vector3 person)
        {
            person = default;
            var nearest = 4.2f;
            foreach (var actor in Sidewalk)
            {
                if (!actor.isActiveAndEnabled) continue;
                var other = actor.transform.position;
                var ahead = (other.z - origin.z) * heading;
                if (ahead <= 0 || ahead >= nearest || Mathf.Abs(other.x - origin.x) > .95f) continue;
                nearest = ahead;
                person = other;
            }
            return nearest < 4.2f;
        }

        private void Start()
        {
            if (IsPerformer) Sidewalk.Add(this);
            _car=player!=null ? player.GetComponent<Rigidbody>() : null;
            var animation = GetComponentInChildren<Animation>();
            if (animation != null && poseClip != null)
            {
                // Distance culling below already stops distant performers. Keep
                // hand poses active when a performer enters the camera view.
                if (IsPerformer) animation.cullingType = AnimationCullingType.AlwaysAnimate;
                _appearance = new PedestrianAppearance(transform, animation, IsPerformer);
                _gait = new PedestrianGait(animation, poseClip, 1.3f, _appearance);
            }
            _renderers=GetComponentsInChildren<Renderer>();
        }

        private void Update()
        {
            if(Time.deltaTime<=0f)return;
            _appearance?.Restore();
            if(_waypoint<0)
            {
                if(shop!=null && (shop.Evacuating||CarInShop()))
                {
                    var door=shop.transform.TransformPoint(shop.egressLocalPosition);
                    var passage=new Vector3(transform.position.x,transform.position.y,door.z);
                    _escapeRoute=new[] {passage,door,escapePoint};
                    Sidewalk.Add(this);
                    _waypoint = 0;
                }
                else if(IsPerformer&&CityPedestrian.VehicleApproaching(_car,transform.position))
                {
                    _escapeRoute=new[] {escapePoint};
                    foreach(var prop in performanceProps)if(prop!=null)prop.gameObject.SetActive(false);
                    _waypoint = 0;
                }
            }
            if(!IsFleeing)return;
            var step = Time.deltaTime;
            var position = transform.position;
            var direction = _escapeRoute[_waypoint] - position;
            direction.y = 0f;
            if (direction.sqrMagnitude < .05f)
            {
                _waypoint++;
                if (HasEvacuated)
                {
                    _gait?.SetSpeed(0f);
                    return;
                }
                direction = _escapeRoute[_waypoint] - position;
                direction.y = 0f;
            }
            var heading = transform.rotation;
            var pace = PedestrianGait.FacingSpeed(ref heading, direction, 4.1f, 440f, step);
            _fleeSpeed = Mathf.MoveTowards(_fleeSpeed, pace, 12f * step);
            var travel = Mathf.Min(_fleeSpeed, pace) * step;
            // Keep the stride facing along the path as the actor rounds the
            // exit. A small inward correction still lines up the narrow door.
            var forward = Vector3.Slerp(heading * Vector3.forward, direction.normalized, .24f);
            var next = position + forward * Mathf.Min(direction.magnitude, travel);
            transform.SetPositionAndRotation(next, heading);
            _gait?.SetSpeed(Vector3.Distance(position, next) / step);
        }

        private bool CarInShop()
        {
            if(_car==null)return false;
            var car=shop.transform.InverseTransformPoint(_car.position);
            var door=shop.egressLocalPosition;
            var depth=(car.x-door.x)*shop.side;
            var centerZ=shop.attendantLocalPosition.z-1.15f;
            return depth>.32f&&depth<7.55f&&Mathf.Abs(car.z-centerZ)<shop.size.z*.5f&&car.y<3f;
        }

        private void LateUpdate()
        {
            var distance=player==null ? 0 : (transform.position-player.position).sqrMagnitude;
            if (IsPerformer && _waypoint < 0 && distance < 60*60)
                _appearance?.Juggle(performanceProps);
            else if (distance < 25*25 && Time.deltaTime > 0f)
                _appearance?.Look(player, IsFleeing);
            if(Time.unscaledTime<_next)return;_next=Time.unscaledTime+.4f;
            var visible = distance < 90 * 90;
            foreach(var renderer in _renderers)
            {renderer.enabled=visible;renderer.shadowCastingMode=distance<38*38 ? UnityEngine.Rendering.ShadowCastingMode.On : UnityEngine.Rendering.ShadowCastingMode.Off;}
            _gait?.SetVisible(visible && (IsFleeing || distance < 48 * 48));
        }
    }
}
