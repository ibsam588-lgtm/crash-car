using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    public readonly struct CityDestination
    {
        public readonly string name, description;
        public readonly Vector3 position, entrance;
        public CityDestination(string name,string description,Vector3 position,Vector3 entrance)
        { this.name=name;this.description=description;this.position=position;this.entrance=entrance; }
    }

    public sealed class CityRoadNetwork : MonoBehaviour
    {
        // The city is baked into the release scene. Dress it before CityVisibility and
        // the breakable renderer collect their meshes in Start.
        private CityShopfronts _shopfronts;
        private CityGrassBlades _grass;
        private void Awake()
        {
            _shopfronts = new CityShopfronts(this);
            CoastalHorizon.Build(transform);
            MarinaFleet.Build(transform);
        }
        private void Start() => _grass = new CityGrassBlades(transform);
        private void LateUpdate() => _grass?.Draw();
        private void OnDestroy()
        {
            _grass?.Dispose();
            _shopfronts?.Dispose();
        }

        public const float MinX=-310,MaxX=310,MinZ=-410,MaxZ=650;
        public const float AvenueHalfWidth = 9f, CrossStreetHalfWidth = 7f;
        public const float CurbsideLightOffset = AvenueHalfWidth + .9f;
        public static readonly float[] CrossStreetZ={-380,-280,-180,-110,-58,35,108,187,266,315,410,510,610};
        public static readonly float[] AvenueX={-270,-162,-54,0,54,162,270};
        internal const float CoastX = 296f, CoastStart = -385f, CoastEnd = 615f;
        internal static readonly float[] NavigationRoadX={-270,-162,-54,0,54,162,270,CoastX};
        public const float ArrivalRadius = 23f;
        public static readonly CityDestination[] Places=
        {
            new("OLD TOWN","Historic shops and downtown streets",new Vector3(2.3f,.15f,35),new Vector3(2.3f,.15f,35)),
            new("SUNSET MARINA","Piers, boats and a waterfront drive",new Vector3(296,.15f,548),new Vector3(296,.15f,510)),
            new("VISTA BEACH","Boardwalk, beach and coastal parking",new Vector3(296,.15f,-235),new Vector3(296,.15f,-280)),
            new("PALOMA PARK","Tree-lined paths and a fountain plaza",new Vector3(108,.15f,435),new Vector3(108,.15f,410)),
            new("FREIGHT YARD","Warehouses and container service lanes",new Vector3(-216,.15f,225),new Vector3(-216,.15f,187)),
            new("APEX MOTOR PARK","An open driving circuit and paddock",new Vector3(-216,.15f,532),new Vector3(-216,.15f,510))
        };

        public static float Nearest(float[] values,float point)
        { var result=values[0];foreach(var value in values)if(Mathf.Abs(point-value)<Mathf.Abs(point-result))result=value;return result; }
        public static bool InsideWorld(Vector3 position,float margin=0)=>position.x>=MinX+margin&&position.x<=MaxX-margin&&position.z>=MinZ+margin&&position.z<=MaxZ-margin;
        public static string AvenueName(float x)=>x < -210 ? "FOUNDRY AVENUE" : x < -100 ? "HARBOR WEST" : x < -20 ? "WESTSIDE AVENUE" : x < 20 ? "ELYSIAN BOULEVARD" : x < 100 ? "PACIFIC AVENUE" : x < 220 ? "PALOMA DRIVE" : "COAST HIGHWAY";
        public static string DistrictAt(Vector3 position)
        {
            foreach(var place in Places)if(Vector3.Distance(position,place.position)<65f)return place.name;
            if(position.z>390)return position.x<0 ? "NORTHSIDE / MOTOR DISTRICT" : "PALOMA / WATERFRONT";
            if(position.z < -165)return position.x>200 ? "VISTA COAST" : "SOUTH QUARTER";
            return AvenueName(Nearest(AvenueX,position.x));
        }
        public static bool Arrived(Vector3 position, int destination) =>
            (uint)destination < Places.Length &&
            (position - Places[destination].position).sqrMagnitude <= ArrivalRadius * ArrivalRadius;

        // At junctions keep the road that matches the direction of travel.
        private static bool OnAvenue(Vector3 point, Vector3 forward, float avenue, float street)
        {
            var dx = Mathf.Abs(avenue - point.x);
            var dz = Mathf.Abs(street - point.z);
            return dx <= AvenueHalfWidth && dz <= CrossStreetHalfWidth
                ? Mathf.Abs(forward.z) >= Mathf.Abs(forward.x) : dx <= dz;
        }

        public static void NearestRoadPose(Vector3 point,Vector3 forward,out Vector3 position,out Quaternion rotation,
            bool includeCoast = true)
        {
            var avenue=Nearest(includeCoast ? NavigationRoadX : AvenueX,point.x);
            var crossing=Nearest(CrossStreetZ,point.z);
            if(OnAvenue(point,forward,avenue,crossing))
            {
                var direction=forward.z<0 ? -1f : 1f;
                var z = avenue == CoastX ? Mathf.Clamp(point.z,CoastStart+5,CoastEnd-5)
                    : Mathf.Clamp(point.z,MinZ+15,MaxZ-15);
                // The game keeps a 12 m clearance from the east map edge.
                var lane = avenue == CoastX ? 1.8f : 2.3f;
                position=new Vector3(avenue+direction*lane,.2f,z);
                rotation=Quaternion.LookRotation(Vector3.forward*direction);
            }
            else
            {
                var direction=forward.x<0 ? -1f : 1f;
                position=new Vector3(Mathf.Clamp(point.x,MinX+15,MaxX-15),.2f,crossing-direction*2.3f);
                rotation=Quaternion.LookRotation(Vector3.right*direction);
            }
        }
        public static List<Vector3> RouteTo(Vector3 from, int destination)
        {
            var path = new List<Vector3>(6);
            WriteRoute(path, from, Vector3.forward, Mathf.Clamp(destination, 0, Places.Length - 1));
            return path;
        }

        internal static void WriteRoute(List<Vector3> path, Vector3 from, Vector3 forward, int destination)
        {
            var place = Places[destination];
            var gate = place.entrance;
            // Inside a landmark driveway the only remaining leg is the pin.
            if (Mathf.Abs(from.x - gate.x) <= 5f && from.z > gate.z && from.z <= place.position.z)
            {
                path.Add(new Vector3(gate.x, 0, from.z));
                path.Add(place.position);
                return;
            }
            // The coastal drive is continuous. Its cross street is an access option,
            // not a checkpoint that must be visited from the far side of the beach.
            if (gate.x == CoastX)
            {
                if (Mathf.Abs(from.x - CoastX) <= AvenueHalfWidth && from.z >= CoastStart && from.z <= CoastEnd)
                {
                    path.Add(new Vector3(CoastX, 0, from.z));
                    path.Add(place.position);
                    return;
                }
                gate.z = Connector(CrossStreetZ, from.z, place.position.z);
            }
            ToCrossStreet(path, from, forward, gate);
            path.Add(place.position);
        }

        // Pick the shortest connection. On equal lengths stay on the current
        // street until the road closest to the destination, avoiding extra turns.
        private static float Connector(float[] roads, float from, float to)
        {
            var best = roads[0];
            var cost = float.MaxValue;
            foreach (var road in roads)
            {
                var distance = Mathf.Abs(road - from) + Mathf.Abs(to - road);
                if (distance > cost + .01f ||
                    Mathf.Abs(distance - cost) <= .01f && Mathf.Abs(to - road) >= Mathf.Abs(to - best)) continue;
                best = road;
                cost = distance;
            }
            return best;
        }

        private static void ToCrossStreet(List<Vector3> path, Vector3 from, Vector3 forward, Vector3 gate)
        {
            var avenue = Nearest(NavigationRoadX, from.x);
            var crossing = Nearest(CrossStreetZ, from.z);
            if (OnAvenue(from, forward, avenue, crossing))
            {
                path.Add(new Vector3(avenue, 0, from.z));
                path.Add(new Vector3(avenue, 0, gate.z));
            }
            else
            {
                path.Add(new Vector3(from.x, 0, crossing));
                if (crossing != gate.z)
                {
                    avenue = Connector(NavigationRoadX, from.x, gate.x);
                    path.Add(new Vector3(avenue, 0, crossing));
                    path.Add(new Vector3(avenue, 0, gate.z));
                }
            }
            path.Add(gate);
        }

        internal static void WriteRampRoute(List<Vector3> path, Vector3 from, Vector3 forward, int index)
        {
            var ramp = StuntRamps.Specs[index];
            var heading = Quaternion.Euler(0, ramp.yaw, 0) * Vector3.forward;
            var deck = ramp.position;
            var approach = Vector3.Dot(deck - from, heading);
            // Do not send a car already lined up for a jump back to the run-up.
            if (Mathf.Abs(from.x - deck.x) < 5 && approach >= 0 &&
                (index == 0 || from.z >= 510 && from.z <= 594))
            {
                path.Add(new Vector3(deck.x, 0, from.z));
            }
            else if (index == 0)
            {
                // Return via the cross street south of the launch, keeping the
                // southbound descent clear of the ramp's vertical backstop.
                ToCrossStreet(path, from, forward, new Vector3(deck.x, 0, -58));
                for (int i = 0; i + 1 < path.Count; i++)
                    if (path[i].x == 0 && path[i].z >= -58) path[i] += Vector3.left * 2.3f;
            }
            else
            {
                var onCircuit = from.x >= -256 && from.x <= -176 && from.z >= 515 && from.z <= 594;
                var northbound = heading.z > 0;
                // Use the open strip between the gantry posts to loop round the
                // decks. The return ramp launches south from the top of the park.
                const float bypassX = -229;
                if (onCircuit)
                {
                    path.Add(from);
                    path.Add(new Vector3(bypassX, 0, from.z));
                }
                else ToCrossStreet(path, from, forward, new Vector3(northbound ? deck.x : bypassX, 0, 510));
                if (onCircuit || !northbound)
                {
                    var runUpZ = northbound ? 516 : 592;
                    path.Add(new Vector3(bypassX, 0, runUpZ));
                    path.Add(new Vector3(deck.x, 0, runUpZ));
                }
            }
            path.Add(deck);
        }
    }
}
