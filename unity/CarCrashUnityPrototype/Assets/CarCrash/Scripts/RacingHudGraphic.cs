using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    // Resolution-independent HUD art; no baked gauge or mock telemetry textures.
    [RequireComponent(typeof(CanvasRenderer))]
    public sealed partial class RacingHudGraphic : MaskableGraphic
    {
        public enum Shape { Panel, Gauge, Radar, Atmosphere, CityMap, Circle, Icon, CoursePreview, ImpactArt, RaceArt, CoastArt, HomeShade, RaceStripe, WantedStars }
        public enum Symbol { Play, ArrowLeft, ArrowRight, Map, Camera, Recover, Pause, Garage, Bolt, Plus, Minus, Locate, Lock, Day, Sunset, Night, Sliders, Cloud, Gift, Flag, Network, Guide, Burst, Compass, SteerLeft, SteerRight, Shield, Check, Ramp }
        public Symbol symbol;
        public float cornerRadius=16,strokeWidth=1;
        public Color borderColor=CoastalHudTheme.Border;
        private readonly Vector2[] _outer=new Vector2[36],_inner=new Vector2[36];
        public Shape shape;
        public float value;
        internal float starFade;
        public bool boosting;
        public bool showroom;
        public Transform player;
        public MovingTrafficObstacle[] traffic;
        public StreetCompetition competition;
        public bool showRamps;
        public BoxCollider[] cityBuildings;
        public CityNavigator navigation;
        public ImpactMission mission;
        public ImpactCourse previewCourse;
        public Color accent = CoastalHudTheme.Seafoam;

        protected override void OnPopulateMesh(VertexHelper vh)
        {
            vh.Clear();
            var r = rectTransform.rect;
            switch (shape)
            {
                case Shape.HomeShade:
                    var baseColor = new Color(.023f,.044f,.085f,1);
                    var clear = new Color(baseColor.r,baseColor.g,baseColor.b,0);
                    Vector2 At(float y) => new(r.xMax, r.yMin + y*r.height);
                    GradientQuad(vh,r.min,At(.23f),baseColor,baseColor);
                    GradientQuad(vh,new Vector2(r.xMin,At(.23f).y),At(.49f),baseColor,clear);
                    GradientQuad(vh,new Vector2(r.xMin,At(.6f).y),At(.82f),clear,baseColor*.92f);
                    GradientQuad(vh,new Vector2(r.xMin,At(.82f).y),r.max,baseColor*.92f,baseColor);
                    if (showroom)
                    {
                        var edge = new Vector2(r.xMin+r.width*.57f,r.yMin);
                        Four(vh,new Vector2(r.xMin,r.yMax),r.min,edge,new Vector2(edge.x,r.yMax),baseColor,clear);
                    }
                    break;
                case Shape.RaceStripe:
                    for (var i=0; i<3; i++)
                    {
                        var a = r.min + Vector2.right * r.width * .23f * i;
                        var delta = new Vector2(r.width*.29f,r.height);
                        var dx = new Vector2(r.width*.15f,0);
                        var tint = color; tint.a *= .28f+i*.36f;
                        Four(vh,a,a+dx,a+dx+delta,a+delta,tint,tint);
                    }
                    break;
                case Shape.Gauge: Gauge(vh, r); break;
                case Shape.WantedStars: WantedStars(vh, r); break;
                case Shape.Radar: Radar(vh, r); break;
                case Shape.CityMap: Radar(vh,r);break;
                case Shape.Atmosphere: Atmosphere(vh, r); break;
                case Shape.Circle:
                    var radius=Mathf.Min(r.width,r.height)*.5f;
                    if(borderColor.a>0&&strokeWidth>0){Disc(vh,r.center,radius,borderColor);Disc(vh,r.center,Mathf.Max(0,radius-strokeWidth),color);}
                    else Disc(vh,r.center,radius,color);
                    break;
                case Shape.Icon: Icon(vh,r);break;
                case Shape.CoursePreview: CoursePreview(vh, r);break;
                case Shape.ImpactArt: DrawCoupe(vh, r);break;
                case Shape.RaceArt: DrawFlag(vh, r);break;
                case Shape.CoastArt: DrawCoast(vh, r);break;
                default: Panel(vh, r); break;
            }
        }

        private void Panel(VertexHelper vh, Rect r)
        {
            var radius=Mathf.Min(cornerRadius,Mathf.Min(r.width,r.height)*.5f);
            RoundedPoints(r,radius,_outer);
            var start = vh.currentVertCount;
            var top=new Color(color.r*1.14f,color.g*1.14f,color.b*1.14f,color.a);
            vh.AddVert(r.center,Color.Lerp(color,top,.5f),Vector2.zero);
            for(var i=0;i<_outer.Length;i++)vh.AddVert(_outer[i],Color.Lerp(color,top,Mathf.InverseLerp(r.yMin,r.yMax,_outer[i].y)),Vector2.zero);
            for(var i=0;i<_outer.Length;i++)vh.AddTriangle(start,start+1+i,start+1+(i+1)%_outer.Length);
            if(strokeWidth<=0||borderColor.a<=0)return;
            var inset=new Rect(r.xMin+strokeWidth,r.yMin+strokeWidth,r.width-strokeWidth*2,r.height-strokeWidth*2);
            RoundedPoints(inset,Mathf.Max(0,radius-strokeWidth),_inner);
            var border=borderColor;border.a*=color.a;
            for(var i=0;i<_outer.Length;i++){var j=(i+1)%_outer.Length;Four(vh,_outer[i],_outer[j],_inner[j],_inner[i],border,border);}
        }

        private static void RoundedPoints(Rect r,float radius,Vector2[] points)
        {
            for(var corner=0;corner<4;corner++)
            {
                var center=new Vector2(corner is 0 or 3 ? r.xMax-radius : r.xMin+radius,corner<2 ? r.yMax-radius : r.yMin+radius);
                for(var step=0;step<=8;step++)
                {
                    var angle=(corner*90+step*90f/8)*Mathf.Deg2Rad;
                    points[corner*9+step]=center+new Vector2(Mathf.Cos(angle),Mathf.Sin(angle))*radius;
                }
            }
        }

        private void Icon(VertexHelper vh,Rect r)
        {
            Vector2 P(float x,float y)=>new(r.xMin+x*r.width,r.yMin+y*r.height);
            void L(float x,float y,float a,float b)=>Line(vh,P(x,y),P(a,b),Mathf.Max(1.5f,r.width*.075f),color);
            switch(symbol)
            {
                case Symbol.Check:
                    L(.12f,.52f,.39f,.23f); L(.39f,.23f,.89f,.8f); break;
                case Symbol.Ramp:
                    RampArrow(vh,r.center,Vector2.up,r.width*.42f,color); break;
                case Symbol.Sliders:
                    L(.1f,.7f,.9f,.7f); L(.1f,.3f,.9f,.3f);
                    Disc(vh,P(.33f,.7f),r.width*.115f,color); Disc(vh,P(.69f,.3f),r.width*.115f,color);break;
                case Symbol.Guide:
                    CircleArc(vh,r.center,r.width*.39f,r.width*.066f,0,360,color);
                    L(.5f,.24f,.5f,.55f);Disc(vh,P(.5f,.7f),r.width*.048f,color);break;
                case Symbol.Cloud:
                    L(.23f,.34f,.77f,.34f);CircleArc(vh,P(.23f,.5f),r.width*.16f,r.width*.07f,85,185,color);
                    CircleArc(vh,P(.77f,.5f),r.width*.16f,r.width*.07f,-90,185,color);
                    CircleArc(vh,P(.5f,.62f),r.width*.26f,r.width*.07f,0,180,color);
                    L(.37f,.24f,.29f,.08f); L(.62f,.24f,.54f,.08f);break;
                case Symbol.Gift:
                    L(.14f,.64f,.86f,.64f);L(.14f,.47f,.86f,.47f);L(.15f,.64f,.15f,.47f);L(.85f,.64f,.85f,.47f);
                    L(.2f,.47f,.2f,.12f);L(.8f,.47f,.8f,.12f);L(.2f,.12f,.8f,.12f);L(.5f,.12f,.5f,.64f);
                    CircleArc(vh,P(.37f,.77f),r.width*.125f,r.width*.06f,0,360,color);
                    CircleArc(vh,P(.63f,.77f),r.width*.125f,r.width*.06f,0,360,color);break;
                case Symbol.Flag:
                    L(.16f,.1f,.16f,.9f);
                    for(int i=0;i<5;i++) for(int j=0;j<3;j++)
                        if ((i+j)%2 == 0) Quad(vh,P(.18f+.142f*i,.43f+.15f*j),P(.322f+.142f*i,.58f+.15f*j),color);
                    break;
                case Symbol.Network:
                    for(int i=0;i<3;i++) CircleArc(vh,P(.5f,.1f),r.width*(.25f+.23f*i),r.width*.075f,46,88,color);
                    Disc(vh,P(.5f,.15f),r.width*.075f,color);break;
                case Symbol.Compass:
                    CircleArc(vh,r.center,r.width*.405f,r.width*.065f,0,360,color);
                    Triangle(vh,P(.72f,.74f),P(.57f,.4f),P(.28f,.26f),color);
                    Triangle(vh,P(.72f,.74f),P(.43f,.6f),P(.28f,.26f),color);break;
                case Symbol.Burst:
                    L(.21f,.13f,.29f,.41f);L(.29f,.41f,.08f,.55f);L(.08f,.55f,.34f,.59f);
                    L(.34f,.59f,.3f,.9f);L(.3f,.9f,.5f,.71f);L(.5f,.71f,.83f,.88f);
                    L(.83f,.88f,.72f,.58f);L(.72f,.58f,.94f,.39f);L(.94f,.39f,.65f,.4f);
                    L(.65f,.4f,.65f,.12f);L(.65f,.12f,.48f,.29f);L(.48f,.29f,.21f,.13f);break;
                case Symbol.SteerLeft:
                case Symbol.SteerRight:
                    var sign = symbol == Symbol.SteerLeft ? -1 : 1;
                    for (var i = 0; i < 2; i++)
                    {
                        var x = .5f + sign * (i == 0 ? .32f : -.05f);
                        var tint = i == 0 ? color : new Color(color.r, color.g, color.b, color.a * .52f);
                        var tip = P(x, .5f);
                        Line(vh, P(x - sign * .28f, .18f), tip, r.width * .122f, tint);
                        Line(vh, tip, P(x - sign * .28f, .82f), r.width * .122f, tint);
                        Disc(vh, tip, r.width * .06f, tint);
                    }
                    break;
                case Symbol.Shield:
                    L(.12f,.82f,.5f,.94f); L(.5f,.94f,.88f,.82f);
                    L(.12f,.82f,.18f,.34f); L(.18f,.34f,.5f,.08f);
                    L(.88f,.82f,.82f,.34f); L(.82f,.34f,.5f,.08f);
                    break;
                case Symbol.Play:Triangle(vh,P(.29f,.15f),P(.85f,.5f),P(.29f,.85f),color);break;
                case Symbol.ArrowLeft:L(.82f,.5f,.18f,.5f);L(.18f,.5f,.48f,.8f);L(.18f,.5f,.48f,.2f);break;
                case Symbol.ArrowRight:L(.18f,.5f,.82f,.5f);L(.82f,.5f,.52f,.8f);L(.82f,.5f,.52f,.2f);break;
                case Symbol.Pause:L(.34f,.2f,.34f,.8f);L(.67f,.2f,.67f,.8f);break;
                case Symbol.Plus:L(.2f,.5f,.8f,.5f);L(.5f,.2f,.5f,.8f);break;
                case Symbol.Minus:L(.2f,.5f,.8f,.5f);break;
                case Symbol.Bolt:L(.62f,.92f,.27f,.47f);L(.27f,.47f,.7f,.53f);L(.7f,.53f,.38f,.08f);break;
                case Symbol.Map:L(.12f,.25f,.12f,.8f);L(.12f,.8f,.37f,.9f);L(.37f,.9f,.65f,.76f);L(.65f,.76f,.88f,.86f);L(.88f,.86f,.88f,.3f);L(.88f,.3f,.65f,.2f);L(.65f,.2f,.37f,.34f);L(.37f,.34f,.12f,.25f);L(.37f,.34f,.37f,.9f);L(.65f,.2f,.65f,.76f);break;
                case Symbol.Camera:L(.14f,.24f,.86f,.24f);L(.14f,.24f,.14f,.73f);L(.86f,.24f,.86f,.73f);L(.14f,.73f,.34f,.73f);L(.34f,.73f,.4f,.85f);L(.4f,.85f,.66f,.85f);L(.66f,.85f,.72f,.73f);L(.72f,.73f,.86f,.73f);CircleArc(vh,P(.51f,.49f),r.width*.15f,r.width*.06f,0,360,color);break;
                case Symbol.Garage:L(.12f,.18f,.12f,.65f);L(.12f,.65f,.5f,.88f);L(.5f,.88f,.88f,.65f);L(.88f,.65f,.88f,.18f);L(.27f,.2f,.27f,.52f);L(.27f,.52f,.73f,.52f);L(.73f,.52f,.73f,.2f);L(.27f,.36f,.73f,.36f);break;
                case Symbol.Recover:CircleArc(vh,P(.5f,.5f),r.width*.32f,r.width*.065f,65,295,color);L(.82f,.5f,.67f,.65f);L(.82f,.5f,.96f,.65f);break;
                case Symbol.Locate:CircleArc(vh,r.center,r.width*.25f,r.width*.06f,0,360,color);L(.5f,.05f,.5f,.25f);L(.5f,.75f,.5f,.95f);L(.05f,.5f,.25f,.5f);L(.75f,.5f,.95f,.5f);break;
                case Symbol.Lock:
                    L(.27f,.17f,.73f,.17f); L(.73f,.17f,.73f,.55f); L(.73f,.55f,.27f,.55f); L(.27f,.55f,.27f,.17f);
                    L(.35f,.55f,.35f,.77f); L(.35f,.77f,.43f,.87f); L(.43f,.87f,.57f,.87f); L(.57f,.87f,.65f,.77f); L(.65f,.77f,.65f,.55f);
                    break;
                case Symbol.Day:
                    CircleArc(vh,r.center,r.width*.25f,r.width*.08f,0,360,color);
                    L(.04f,.5f,.18f,.5f); L(.82f,.5f,.96f,.5f); L(.5f,.04f,.5f,.18f); L(.5f,.82f,.5f,.96f);
                    L(.17f,.17f,.27f,.27f); L(.73f,.73f,.83f,.83f); L(.17f,.83f,.27f,.73f); L(.73f,.27f,.83f,.17f);
                    break;
                case Symbol.Sunset:
                    CircleArc(vh,P(.5f,.35f),r.width*.27f,r.width*.08f,0,180,color);
                    L(.04f,.35f,.96f,.35f); L(.21f,.15f,.79f,.15f);
                    L(.13f,.72f,.24f,.61f); L(.5f,.87f,.5f,.72f); L(.87f,.72f,.76f,.61f);
                    break;
                case Symbol.Night:
                    CircleArc(vh,P(.45f,.5f),r.width*.395f,r.width*.08f,90,270,color);
                    CircleArc(vh,P(.778f,.828f),r.width*.415f,r.width*.08f,168,114,color);
                    L(.74f,.66f,.74f,.92f); L(.61f,.79f,.87f,.79f);
                    break;
            }
        }

        private void Gauge(VertexHelper vh, Rect r)
        {
            Panel(vh, r);
            const int segments = 16;
            var step = (r.width - 22f) / segments;
            var progress = Mathf.Clamp01(value) * segments;
            for (var i = 0; i < segments; i++)
            {
                var hot = i >= segments - 3;
                var light = hot ? CoastalHudTheme.Coral : boosting ? CoastalHudTheme.Amber : accent;
                var dim = hot ? new Color(.84f,.34f,.27f,.42f) : new Color(.71f,.84f,.94f,.23f);
                var tint = Color.Lerp(dim, light, Mathf.Clamp01(progress - i));
                var left = new Vector2(r.xMin + 10f + step * i, r.yMax - 15f);
                var right = left + Vector2.right * (step - 1.25f);
                var rise = new Vector2(2.4f, 5f + i * .18f);
                Four(vh, left, right, right + rise, left + rise, tint, tint);
            }
        }

        private void WantedStars(VertexHelper vh, Rect r)
        {
            var step = r.width / 5f;
            var radius = Mathf.Min(step * .47f, r.height * .5f);
            var outline = new Color(color.r, color.g, color.b, .74f);
            // Alternate the five points with the five inner corners. The unfilled
            // stars use the same outline, independent of the current font.
            for (var i = 0; i < 10; i++)
            {
                var angle = i * Mathf.PI / 5f;
                _outer[i] = new Vector2(Mathf.Sin(angle), Mathf.Cos(angle)) * (i % 2 == 0 ? radius : radius * .48f);
            }
            for (var star = 0; star < 5; star++)
            {
                var center = new Vector2(r.xMin + (star + .5f) * step, r.center.y);
                // Drain just the next star, leaving its outline in place. The
                // bar under the row tracks the full five-second escape.
                var fading = star == (int)value - 1 && starFade > 0f;
                var fill = fading ? Color.Lerp(color, accent, Mathf.Min(1f, starFade * 4f)) : color;
                var scale = fading ? 1f - starFade : 1f;
                for (var i = 0; i < 10; i++)
                {
                    var a = _outer[i];
                    var b = _outer[(i + 1) % 10];
                    if (star < value) Triangle(vh, center, center + a * scale, center + b * scale, fill);
                    if (fading || star >= value)
                        Four(vh, center + a, center + b, center + b * .69f, center + a * .69f, outline, outline);
                }
            }
        }

        private void Radar(VertexHelper vh, Rect r)
        {
            Panel(vh, r);
            var inner = new Rect(r.xMin + 4, r.yMin + 4, r.width - 8, r.height - 8);
            if (player == null) return;
            var overview=shape==Shape.CityMap;
            var spanX=overview ? CityRoadNetwork.MaxX-CityRoadNetwork.MinX : 240f;
            // Preserve the angle of turns on the rectangular mini map.
            var spanZ=overview ? CityRoadNetwork.MaxZ-CityRoadNetwork.MinZ : spanX * inner.height / inner.width;
            var center=overview ? new Vector3(0,0,(CityRoadNetwork.MinZ+CityRoadNetwork.MaxZ)*.5f) : player.position;
            var scale=overview ? Mathf.Min(inner.width/spanX,inner.height/spanZ) : 0;
            Vector2 Map(Vector3 world) => new(inner.center.x+(world.x-center.x)*(overview ? scale : inner.width/spanX),
                inner.center.y+(world.z-center.z)*(overview ? scale : inner.height/spanZ));
            // Give the road a visible eastern boundary. The sand and docks are
            // landmarks beyond the driving limit, never an extension of a route.
            void CoastBand(float west, float east, float south, float north, Color tint)
            {
                var a = Map(new Vector3(west, 0, south));
                var b = Map(new Vector3(east, 0, north));
                var min = Vector2.Max(inner.min, a);
                var max = Vector2.Min(inner.max, b);
                if (min.x < max.x && min.y < max.y) Quad(vh, min, max, tint);
            }
            if (Map(new Vector3(CityRoadNetwork.MaxX,0,0)).x < inner.xMax)
            {
                CoastBand(CityRoadNetwork.MaxX, overview ? 383 : 440, CityRoadNetwork.MinZ, CityRoadNetwork.MaxZ, new Color32(17,55,81,255));
                CoastBand(CityRoadNetwork.MaxX, 322, CityRoadNetwork.MinZ, 493, new Color32(118,105,73,255));
                CoastBand(322, 326, CityRoadNetwork.MinZ, 493, new Color32(39,102,117,255));
                CoastBand(CityRoadNetwork.MaxX, 314, 493, 639, new Color32(54,120,129,255));
                for (int i = 0; i < 3; i++)
                {
                    float z = i == 0 ? 530 : i == 1 ? 565 : 598;
                    CoastBand(314, 357, z-2, z+2, new Color32(118,105,73,255));
                }
            }
            if (cityBuildings != null)
            {
                foreach (var building in cityBuildings)
                {
                    if (building == null) continue;
                    var bounds = building.bounds;
                    if (bounds.size.y < 4f) continue;
                    var a = Map(bounds.min); var b = Map(bounds.max);
                    var min = new Vector2(Mathf.Max(inner.xMin, a.x), Mathf.Max(inner.yMin, a.y));
                    var max = new Vector2(Mathf.Min(inner.xMax, b.x), Mathf.Min(inner.yMax, b.y));
                    if (min.x < max.x && min.y < max.y) Quad(vh, min, max, CoastalHudTheme.MapBuilding);
                }
            }
            foreach (var avenue in CityRoadNetwork.AvenueX)
            {
                var x = Map(new Vector3(avenue, 0, player.position.z)).x;
                if (x < inner.xMin || x > inner.xMax) continue;
                var width = Mathf.Max(2f,18f*(overview ? scale : inner.width/spanX));
                var bottom=Mathf.Max(inner.yMin,Map(new Vector3(avenue,0,CityRoadNetwork.MinZ)).y);
                var top=Mathf.Min(inner.yMax,Map(new Vector3(avenue,0,CityRoadNetwork.MaxZ)).y);
                Quad(vh, new Vector2(Mathf.Max(inner.xMin, x - width * .5f), bottom),
                    new Vector2(Mathf.Min(inner.xMax, x + width * .5f), top),CoastalHudTheme.MapRoad);
            }
            foreach (var crossing in CityRoadNetwork.CrossStreetZ)
            {
                var y = Map(new Vector3(player.position.x, 0, crossing)).y;
                if (y < inner.yMin || y > inner.yMax) continue;
                var width = Mathf.Max(2f,14f*(overview ? scale : inner.height/spanZ));
                Quad(vh, new Vector2(Mathf.Max(inner.xMin,Map(new Vector3(CityRoadNetwork.MinX,0,crossing)).x), Mathf.Max(inner.yMin, y - width * .5f)),
                    new Vector2(Mathf.Min(inner.xMax,Map(new Vector3(CityRoadNetwork.MaxX,0,crossing)).x), Mathf.Min(inner.yMax, y + width * .5f)), CoastalHudTheme.MapRoad);
            }
            var coastSouth=Map(new Vector3(CityRoadNetwork.CoastX,0,CityRoadNetwork.CoastStart));
            var coastNorth=Map(new Vector3(CityRoadNetwork.CoastX,0,CityRoadNetwork.CoastEnd));
            if(coastSouth.x>=inner.xMin&&coastSouth.x<=inner.xMax&&coastNorth.y>=inner.yMin&&coastSouth.y<=inner.yMax)
                Line(vh,new Vector2(coastSouth.x,Mathf.Max(inner.yMin,coastSouth.y)),new Vector2(coastNorth.x,Mathf.Min(inner.yMax,coastNorth.y)),Mathf.Max(2,14*(overview ? scale : inner.width/spanX)),CoastalHudTheme.MapRoad);
            if (mission?.Course != null || navigation != null)
            {
                var previous=player.position;
                var route = mission?.Course != null ? mission.Guidance : navigation.Route;
                foreach(var waypoint in route)
                {
                    var a=Map(previous);var b=Map(waypoint);previous=waypoint;
                    if((a.x<inner.xMin&&b.x<inner.xMin)||(a.x>inner.xMax&&b.x>inner.xMax)||(a.y<inner.yMin&&b.y<inner.yMin)||(a.y>inner.yMax&&b.y>inner.yMax))continue;
                    a=new Vector2(Mathf.Clamp(a.x,inner.xMin,inner.xMax),Mathf.Clamp(a.y,inner.yMin,inner.yMax));
                    b=new Vector2(Mathf.Clamp(b.x,inner.xMin,inner.xMax),Mathf.Clamp(b.y,inner.yMin,inner.yMax));
                    Line(vh,a,b,overview ? 6 : 4,CoastalHudTheme.Ink);
                    Line(vh,a,b,overview ? 3 : 2.5f,accent);
                }
            }
            var p = Map(player.position);
            // Missions use their own checkpoint line. No unrelated city pins over it.
            if (mission?.Course == null && (!overview || !showRamps))
            {
                for (int i = 0; i < CityRoadNetwork.Places.Length; i++)
                {
                    var marker = Map(CityRoadNetwork.Places[i].position);
                    if (!inner.Contains(marker)) continue;
                    var active = navigation != null && navigation.Destination == i;
                    var visited = navigation != null && (navigation.VisitedMask & (1 << i)) != 0;
                    var ink = CoastalHudTheme.Ink;
                    if (overview)
                    {
                        var offset = PlacePinOffset(marker - p);
                        if (offset != Vector2.zero) Line(vh, marker, marker + offset, 2, CoastalHudTheme.Muted);
                        marker += offset;
                    }
                    Disc(vh, marker, overview ? (active ? 16 : 14) : 5f, ink);
                    Disc(vh, marker, overview ? 12f : 3.5f, active ? CoastalHudTheme.Amber : visited ? accent : CoastalHudTheme.Cream);
                    if (overview && visited)
                    {
                        var check = marker + new Vector2(11, 11);
                        Disc(vh, check, 7f, ink);
                        Line(vh, check + Vector2.left * 4, check + new Vector2(-1, -3), 2, accent);
                        Line(vh, check + new Vector2(-1, -3), check + new Vector2(4, 3), 2, accent);
                    }
                }
            }
            if (mission?.Course == null && (!overview || showRamps))
            {
                int placed = 0;
                for (int i = 0; i < StuntRamps.Specs.Length; i++)
                {
                    var spec = StuntRamps.Specs[i];
                    var marker = Map(spec.position);
                    if (!inner.Contains(marker)) continue;
                    var heading = spec.yaw == 0 ? Vector2.up : Vector2.down;
                    float size = overview ? 10 : 6;
                    var spot = MapMarkerSpot(inner, p, marker, size, placed++);
                    if (overview) Line(vh, marker, spot, 2, CoastalHudTheme.Muted);
                    Disc(vh, spot, size + 1, CoastalHudTheme.Ink);
                    RampArrow(vh, spot, heading, size * .77f,
                        navigation != null && navigation.RampDestination == i ? CoastalHudTheme.Amber : accent);
                }
            }
            if (traffic != null)
            {
                foreach (var target in traffic)
                {
                    if (target == null || !target.gameObject.activeInHierarchy) continue;
                    var point = Map(target.transform.position);
                    if (!inner.Contains(point)) continue;
                    Disc(vh, point, 2f, target.IsReleased ? CoastalHudTheme.Coral : CoastalHudTheme.Muted);
                }
            }
            if (competition != null && competition.FieldSize > 1)
            {
                int placed = 0;
                for (int i = 0; i < competition.FieldSize - 1; ++i)
                    if (competition.TryGetRival(i, out var rival, out var leading))
                        RivalMarker(vh, inner, p, Map(rival.position), rival.forward, i, leading, placed++);
            }
            if (competition != null && competition.WantedLevel > 0)
            {
                var placed = 0;
                for (var i = 0; i < 5; i++)
                    if (competition.TryGetPursuer(i, out var position))
                        PoliceMarker(vh, inner, p, Map(position), overview ? 1.3f : 1f, placed++);
                if (competition.TryGetStarPickup(out var pickup))
                {
                    var radius = overview ? 9f : 7f;
                    var token = MapMarkerSpot(inner, p, Map(pickup), radius, placed);
                    Disc(vh, token, radius, CoastalHudTheme.Seafoam);
                    Disc(vh, token, radius * .78f, CoastalHudTheme.Ink);
                    var last = token + Vector2.up * (radius * .68f);
                    for (int i = 1; i <= 10; i++)
                    {
                        float a = i * Mathf.PI * .2f;
                        var next = token + new Vector2(Mathf.Sin(a), Mathf.Cos(a)) * (radius * (i % 2 == 0 ? .68f : .32f));
                        Triangle(vh, token, last, next, CoastalHudTheme.Amber);
                        last = next;
                    }
                }
            }
            Disc(vh,p,10,new Color(accent.r,accent.g,accent.b,.38f));
            Disc(vh,p,7.5f,CoastalHudTheme.Ink);
            var direction = new Vector2(player.forward.x, player.forward.z).normalized;
            var side = new Vector2(-direction.y, direction.x);
            Triangle(vh, p + direction * 7, p - direction * 4 + side * 5, p - direction * 4 - side * 5, Color.white);
        }

        internal static Vector2 PlacePinOffset(Vector2 fromPlayer) =>
            fromPlayer.sqrMagnitude < 24f * 24f ? Vector2.right * (fromPlayer.x < 0 ? -25 : 25) : Vector2.zero;

        private static void RampArrow(VertexHelper vh, Vector2 center, Vector2 forward, float radius, Color tint)
        {
            var wing = new Vector2(-forward.y, forward.x) * radius * .72f;
            for (var row = 0; row < 2; row++)
            {
                var tip = center + forward * radius * (row == 0 ? .72f : -.06f);
                var tail = tip - forward * radius * .58f;
                Line(vh, tail + wing, tip, radius * .36f, tint);
                Line(vh, tip, tail - wing, radius * .36f, tint);
            }
        }

        // Separate nearby bearings on the small radar. Reuse the panel's scratch
        // vertices once its geometry has been submitted to avoid per-frame garbage.
        private Vector2 MapMarkerSpot(Rect bounds, Vector2 driver, Vector2 target, float size, int placed)
        {
            var delta = target - driver;
            var direction = delta.sqrMagnitude < .001f ? Vector2.up : delta.normalized;
            var center = driver + direction * Mathf.Max(delta.magnitude, 9f + size);
            var inset = Vector2.one * size;
            var step = Mathf.Abs(direction.y) > Mathf.Abs(direction.x) ? Vector2.right : Vector2.up;
            Vector2 spot = default;
            for (int attempt = 0; attempt <= 6; attempt++)
            {
                int shift = ((attempt + 1) / 2) * (attempt % 2 == 0 ? -1 : 1);
                var candidate = center + step * (shift * (size * 2f + 1));
                candidate = Vector2.Min(bounds.max - inset, Vector2.Max(bounds.min + inset, candidate));
                if (attempt == 0) spot = candidate;
                if ((candidate - driver).sqrMagnitude < (size + 8) * (size + 8)) continue;
                bool blocked = false;
                for (int j = 0; j < placed; j++)
                    if ((candidate - _outer[j]).sqrMagnitude < 4 * size * size) { blocked = true; break; }
                if (blocked) continue;
                spot = candidate;
                break;
            }
            _outer[placed] = spot;
            return spot;
        }

        private void RivalMarker(VertexHelper vh, Rect bounds, Vector2 driver, Vector2 target, Vector3 forward,
            int index, bool leading, int placed)
        {
            var bearing = target - driver;
            var heading = new Vector2(forward.x, forward.z).normalized;
            if (!bounds.Contains(target))
            {
                // An opponent off-screen gets an edge arrow at the true bearing.
                heading = bearing.normalized;
                var ray = target - bounds.center;
                var inset = bounds.size * .5f - Vector2.one * 6;
                target = bounds.center + ray / Mathf.Max(Mathf.Abs(ray.x) / inset.x, Mathf.Abs(ray.y) / inset.y);
            }
            var center = MapMarkerSpot(bounds, driver, target, 6, placed);
            var side = new Vector2(-heading.y, heading.x);
            var tint = index == 0 ? CoastalHudTheme.Coral : index == 1 ? new Color(.30f,.77f,1f) : CoastalHudTheme.Amber;
            var tail = center - heading * 3f;
            Disc(vh, center, 6.2f, leading ? Color.white : CoastalHudTheme.Ink);
            if (leading) Disc(vh, center, 4.9f, CoastalHudTheme.Ink);
            Triangle(vh, center + heading * 4.6f, tail + side * 3.8f, tail - side * 3.8f, tint);
        }

        private void PoliceMarker(VertexHelper vh, Rect bounds, Vector2 playerPoint, Vector2 point, float size, int placed)
        {
            Color red = new Color32(255, 67, 83, 255);
            Color blue = new Color32(59, 163, 255, 255);
            var ink = CoastalHudTheme.Ink;
            var delta = point - playerPoint;
            var direction = delta.sqrMagnitude < .001f ? Vector2.up : delta.normalized;
            bool outside = !bounds.Contains(point);
            var border = (outside ? Vector2.one * 8f : new Vector2(6f, 3.5f)) * size;
            if (outside)
            {
                // Intersect the bearing with the inset map edge. Clamping x and y
                // independently would point every distant unit towards a corner.
                var ray = point - bounds.center;
                var inset = bounds.size * .5f - border;
                point = bounds.center + ray / Mathf.Max(Mathf.Abs(ray.x) / inset.x, Mathf.Abs(ray.y) / inset.y);
            }
            // Keep the light bar visible beside the player's arrow during contact.
            else if (delta.magnitude < 9f + 6f * size) point = playerPoint + direction * (9f + 6f * size);

            // Separate units on the same bearing by up to two marker widths.
            // Panel has finished drawing, so reuse its scratch space on each map.
            var stride = Mathf.Abs(direction.y) > Mathf.Abs(direction.x) ? Vector2.right * 14f : Vector2.up * 10f;
            var origin = point;
            for (var attempt = 0; attempt < 5; attempt++)
            {
                var step = ((attempt + 1) / 2) * (attempt % 2 == 0 ? -1 : 1);
                var candidate = Vector2.Min(bounds.max - border, Vector2.Max(bounds.min + border, origin + stride * (step * size)));
                if (attempt == 0) point = candidate;
                var blocked = false;
                for (var j = 0; j < placed; j++)
                {
                    var gap = candidate - _outer[j];
                    if (Mathf.Abs(gap.x) < 13f * size && Mathf.Abs(gap.y) < 9f * size) { blocked = true; break; }
                }
                if (blocked) continue;
                point = candidate;
                break;
            }
            _outer[placed] = point;
            if (outside)
            {
                var side = new Vector2(-direction.y, direction.x) * size;
                var forward = direction * size;
                var tip = point + forward * 5f;
                var tail = point - forward * 3f;
                Triangle(vh, tip + forward * 2f, tail + side * 7f - forward, tail - side * 7f - forward, ink);
                Triangle(vh, tip, tail + side * 5f, tail, red);
                Triangle(vh, tip, tail, tail - side * 5f, blue);
                return;
            }

            Quad(vh, point - border, point + border, ink);
            var light = new Vector2(5f, 2.5f) * size;
            Quad(vh, point - light, point + new Vector2(0, light.y), red);
            Quad(vh, point - new Vector2(0, light.y), point + light, blue);
            Line(vh, point - Vector2.up * light.y, point + Vector2.up * light.y, size, Color.white);
        }

        private void CoursePreview(VertexHelper vh, Rect rect)
        {
            Panel(vh, rect);
            var course = previewCourse ?? mission?.Course;
            if (course == null) return;
            var bounds = new Bounds(course.Start, Vector3.zero);
            foreach (var gate in course.Gates)
            {
                bounds.Encapsulate(gate.Position);
                foreach (var turn in gate.Turns) bounds.Encapsulate(turn);
            }

            var inset = new Rect(rect.xMin + 21, rect.yMin + 20, rect.width - 42, rect.height - 40);
            var scale = Mathf.Min(inset.width / Mathf.Max(1, bounds.size.x), inset.height / Mathf.Max(1, bounds.size.z));
            Vector2 Map(Vector3 point) => inset.center + new Vector2(point.x - bounds.center.x, point.z - bounds.center.z) * scale;
            var grid = new Color(.50f,.73f,.66f,.18f);
            for (var x = inset.xMin; x <= inset.xMax; x += 25f) Line(vh, new Vector2(x,inset.yMin), new Vector2(x,inset.yMax), 1f, grid);
            for (var y = inset.yMin; y <= inset.yMax; y += 25f) Line(vh, new Vector2(inset.xMin,y), new Vector2(inset.xMax,y), 1f, grid);

            var previous = Map(course.Start);
            foreach (var gate in course.Gates)
            {
                foreach (var turn in gate.Turns)
                {
                    var point = Map(turn);
                    Line(vh, previous, point, 4, accent);
                    previous = point;
                }
                var endpoint = Map(gate.Position);
                Line(vh, previous, endpoint, 4, accent);
                previous = endpoint;
            }
            Disc(vh, Map(course.Start), 5, new Color(.59f,.94f,.72f));
            for (var i = 0; i < course.Gates.Length; i++)
            {
                var gate = course.Gates[i];
                var point = Map(gate.Position);
                var finish = i == course.Gates.Length - 1;
                var selected = mission?.NextGate == gate;
                var tint = finish ? CoastalHudTheme.Amber : selected ? CoastalHudTheme.Cream : accent;
                Disc(vh, point, selected ? 9 : 7, new Color(.03f,.10f,.14f));
                Disc(vh, point, selected ? 6.5f : 4.6f, tint);
            }
            if (player != null)
            {
                var point = Map(player.position);
                point.x = Mathf.Clamp(point.x, inset.xMin - 7, inset.xMax + 7);
                point.y = Mathf.Clamp(point.y, inset.yMin - 7, inset.yMax + 7);
                var forward = new Vector2(player.forward.x, player.forward.z).normalized;
                var side = new Vector2(-forward.y, forward.x);
                if (competition != null && competition.FieldSize > 1)
                {
                    int placed = 0;
                    for (int i = 0; i < competition.FieldSize - 1; i++)
                        if (competition.TryGetRival(i, out var rival, out var leading))
                            RivalMarker(vh, inset, point, Map(rival.position), rival.forward, i, leading, placed++);
                }
                Triangle(vh, point + forward * 9, point - forward * 6 + side * 6, point - forward * 6 - side * 6, Color.white);
            }
        }

        private void Atmosphere(VertexHelper vh, Rect r)
        {
            var dark = color;
            var topShade = new Color(dark.r, dark.g, dark.b, showroom ? 0.63f : 0.44f);
            GradientQuad(vh, new Vector2(r.xMin, r.yMax - r.height * (showroom ? 0.45f : 0.28f)), new Vector2(r.xMax, r.yMax), Color.clear, topShade);
            GradientQuad(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMax, r.yMin + r.height * 0.38f), dark, Color.clear);
            if (showroom && r.width > r.height * 1.4f)
                Four(vh, new Vector2(r.xMin, r.yMin), new Vector2(r.xMin, r.yMax),
                    new Vector2(r.xMin + r.width * 0.55f, r.yMax), new Vector2(r.xMin + r.width * 0.55f, r.yMin),
                    new Color(.014f, .047f, .043f, .54f), Color.clear);
            if (value < 0.35f) return;
            var tint = boosting ? new Color(1f,.58f,.30f,.21f) : new Color(.90f,.98f,.90f,.10f);
            for (var i = 0; i < 12; i++)
            {
                var t = Mathf.Repeat(Time.unscaledTime * (boosting ? 2f : 1.2f) + i * 0.187f, 1f);
                var side = i % 2 == 0 ? -1f : 1f;
                var x = side < 0f ? r.xMin : r.xMax;
                var y = Mathf.Lerp(r.yMin, r.yMax, i / 12f);
                var end = new Vector2(x + side * 40f * t, y);
                var start = new Vector2(x - side * r.width * 0.1f * (1f - t), Mathf.Lerp(y, r.center.y, 0.1f));
                Line(vh, start, end, boosting ? 2f : 1f, tint);
            }
        }


        private static void CircleArc(VertexHelper vh,Vector2 center,float radius,float thickness,float from,float sweep,Color tint)
        {
            const int steps=40;
            for(var i=0;i<steps;i++)
            {
                var a=(from+sweep*i/steps)*Mathf.Deg2Rad;var b=(from+sweep*(i+1)/steps)*Mathf.Deg2Rad;
                var da=new Vector2(Mathf.Cos(a),Mathf.Sin(a));var db=new Vector2(Mathf.Cos(b),Mathf.Sin(b));
                Four(vh,center+da*radius,center+db*radius,center+db*(radius-thickness),center+da*(radius-thickness),tint,tint);
            }
        }

        private static void Disc(VertexHelper vh, Vector2 center, float radius, Color tint)
        {
            for (var i = 0; i < 48; i++)
            {
                var a = i * Mathf.PI * 2f / 48f;
                var b = (i + 1f) * Mathf.PI * 2f / 48f;
                Triangle(vh, center, center + new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * radius,
                    center + new Vector2(Mathf.Cos(b), Mathf.Sin(b)) * radius, tint);
            }
        }

        private static void Triangle(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Color tint)
        {
            var i = vh.currentVertCount;
            vh.AddVert(a, tint, Vector2.zero); vh.AddVert(b, tint, Vector2.zero); vh.AddVert(c, tint, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2);
        }
        private static void Line(VertexHelper vh, Vector2 a, Vector2 b, float width, Color tint)
        {
            var normal = new Vector2(-(b - a).y, (b - a).x).normalized * width * 0.5f;
            Four(vh, a - normal, b - normal, b + normal, a + normal, tint, tint);
        }
        private static void Quad(VertexHelper vh, Vector2 min, Vector2 max, Color tint) => GradientQuad(vh, min, max, tint, tint);
        private static void GradientQuad(VertexHelper vh, Vector2 min, Vector2 max, Color bottom, Color top)
        {
            Four(vh, min, new Vector2(max.x, min.y), max, new Vector2(min.x, max.y), bottom, top);
        }
        private static void Four(VertexHelper vh, Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color bottom, Color top)
        {
            var i = vh.currentVertCount;
            vh.AddVert(a, bottom, Vector2.zero); vh.AddVert(b, bottom, Vector2.zero);
            vh.AddVert(c, top, Vector2.zero); vh.AddVert(d, top, Vector2.zero);
            vh.AddTriangle(i, i + 1, i + 2); vh.AddTriangle(i + 2, i + 3, i);
        }
    }
}
