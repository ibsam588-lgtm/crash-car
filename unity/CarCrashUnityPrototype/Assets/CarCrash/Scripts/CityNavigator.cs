using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    public sealed class CityNavigator : MonoBehaviour
    {
        public Transform player;
        public int Destination { get; private set; } = -1;
        public int RampDestination { get; private set; } = -1;
        public readonly List<Vector3> Route = new(8);
        private readonly List<Vector3> _turnPath = new(8);
        public IReadOnlyList<Vector3> TurnPath => _turnPath;
        public int VisitedMask { get; private set; }
        public string Discovery { get; private set; }
        private float _discoveryUntil;
        private Vector3 _legStart;
        private string _label;
        private int _approachSpeed;
        private const float CornerRadius = 12f;
        private const float RerouteRadius = 14f;
        private void Awake()=>VisitedMask=PlayerPrefs.GetInt("CarCrash.ExploredPlaces",0);
        public int VisitedCount { get {var count=0;for(var i=0;i<CityRoadNetwork.Places.Length;i++)if((VisitedMask&(1<<i))!=0)count++;return count;} }
        // Market morning teaches one left turn at the light. Starting on this
        // cross street keeps the launch lane free of the avenue traffic.
        public void PositionForMarketMorning(ArcadeVehicleController vehicle)
        {
            vehicle.RecoverAt(new Vector3(-85f, .2f, -60.3f), Quaternion.LookRotation(Vector3.right));
        }

        public void NavigateTo(int destination)
        {
            if ((uint)destination >= CityRoadNetwork.Places.Length) return;
            Destination = destination;
            RampDestination = -1;
            _label = CityRoadNetwork.Places[destination].name;
            Recalculate();
        }

        public void NavigateToRamp(int index)
        {
            if ((uint)index >= StuntRamps.Specs.Length) return;
            RampDestination = index;
            Destination = -1;
            _label = StuntRamps.Specs[index].name.ToUpperInvariant();
            var session = GetComponent<CarCrashHudInput>();
            _approachSpeed = session != null && session.InCareer && session.Goal.Goal == CoastGoal.Launch
                ? session.Goal.JumpSpeed : 35;
            Recalculate();
        }

        public void Recalculate()
        {
            if (player == null || Destination < 0 && RampDestination < 0) return;
            _turnPath.Clear();
            _legStart = player.position;
            if (RampDestination >= 0)
                CityRoadNetwork.WriteRampRoute(_turnPath, _legStart, player.forward, RampDestination);
            else CityRoadNetwork.WriteRoute(_turnPath, _legStart, player.forward, Destination);

            // Merge duplicate intersections and short lane offsets at the pin.
            // They should never produce an extra 90 degree turn sign.
            for (int i = _turnPath.Count - 1; i > 0; i--)
                if ((_turnPath[i] - _turnPath[i - 1]).sqrMagnitude < 9f)
                    _turnPath.RemoveAt(i - 1);
            Route.Clear();
            Route.AddRange(_turnPath);
            Advance(_legStart);
        }

        public void ClearRoute()
        {
            Destination = RampDestination = -1;
            Route.Clear();
            _turnPath.Clear();
        }

        private void Advance(Vector3 position)
        {
            // Keep the incoming part of the turn in TurnPath until the car has
            // crossed the junction so the 3D pointer can show the turn early.
            while (Route.Count > 1 && FlatDistanceSquared(position, Route[0]) < CornerRadius * CornerRadius)
            {
                _legStart = Route[0];
                Route.RemoveAt(0);
                if (_turnPath.Count > Route.Count + 2) _turnPath.RemoveAt(0);
            }
        }

        private static float FlatDistanceSquared(Vector3 a, Vector3 b)
        {
            var offset = a - b;
            return offset.x * offset.x + offset.z * offset.z;
        }

        private bool MissedLeg(Vector3 position)
        {
            var segment = Route[0] - _legStart;
            segment.y = 0f;
            var t = Mathf.Clamp01(Vector3.Dot(position - _legStart, segment) / Mathf.Max(.001f, segment.sqrMagnitude));
            var nearest = _legStart + segment * t;
            return FlatDistanceSquared(position, nearest) > RerouteRadius * RerouteRadius;
        }

        private bool ReachedRamp(Vector3 position)
        {
            var ramp = StuntRamps.Specs[RampDestination];
            var heading = Quaternion.Euler(0, ramp.yaw, 0) * Vector3.forward;
            var along = Vector3.Dot(position - ramp.position, heading);
            return along >= -1f && along <= StuntRamps.Length + 1 &&
                Mathf.Abs(position.x - ramp.position.x) <= ramp.width * .5f &&
                Vector3.Dot(player.forward, heading) > .65f;
        }
        private void Update()
        {
            if(player==null||Time.timeScale<=0)return;
            for(var i=0;i<CityRoadNetwork.Places.Length;i++)
            {
                if ((VisitedMask & (1 << i)) != 0 || !CityRoadNetwork.Arrived(player.position, i)) continue;
                VisitedMask|=1<<i;PlayerPrefs.SetInt("CarCrash.ExploredPlaces",VisitedMask);PlayerPrefs.Save();
                Discovery="DISCOVERED / "+CityRoadNetwork.Places[i].name;_discoveryUntil=Time.unscaledTime+4f;
            }
            if(Time.unscaledTime>_discoveryUntil)Discovery="";
            RefreshRoute();
        }

        public void RefreshRoute()
        {
            if (Route.Count == 0) return;
            var position = player.position;
            if (RampDestination >= 0 ? ReachedRamp(position) : CityRoadNetwork.Arrived(position, Destination))
            {
                ClearRoute();
                return;
            }
            Advance(position);
            if (MissedLeg(position)) Recalculate();
        }
        public string Hint
        {
            get
            {
                if (Route.Count == 0) return Discovery ?? "";
                if (RoadTurnPointers.TryUpcomingTurn(TurnPath, player.position, player.forward,
                    out var corner, out _, out var right))
                {
                    var meters = Mathf.Sqrt(FlatDistanceSquared(corner, player.position));
                    return _label + (right ? " / RIGHT" : " / LEFT") +
                        (meters > 12f ? " IN " + meters.ToString("F0") + " M" : " NOW");
                }
                var distance=Vector3.Distance(player.position,Route[0]);
                for(var i=1;i<Route.Count;i++)distance+=Vector3.Distance(Route[i-1],Route[i]);
                var direction=Route[0]-player.position;direction.y=0;
                var angle=Vector3.SignedAngle(player.forward,direction,Vector3.up);
                var turn=Mathf.Abs(angle)>135 ? "TURN AROUND" : angle>25 ? "RIGHT" : angle < -25 ? "LEFT" : "STRAIGHT";
                if (RampDestination >= 0 && distance <= 30f && turn == "STRAIGHT")
                    return _label + " / " + _approachSpeed + "+ KM/H";
                return _label+" / "+turn+" / "+(distance>1000 ? (distance/1000).ToString("F1")+" KM" : distance.ToString("F0")+" M");
            }
        }
    }
}
