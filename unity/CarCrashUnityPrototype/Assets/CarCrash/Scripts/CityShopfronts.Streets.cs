using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    internal sealed partial class CityShopfronts
    {
        private void DressStreets(CityRoadNetwork city, Geometry geo)
        {
            if (city.transform.Find("Explorable landmarks") == null) return;
            foreach (var x in CityRoadNetwork.NavigationRoadX)
            {
                geo.AvenueDetails(x);
                Attach(city.transform, Save(geo,"Road studs and curb detail " + x));
            }
            // Banners ride on the same breakable streetlights, including when
            // they fall. Limit them to the shops and the waterfront boulevard.
            if (!city.TryGetComponent<CityBreakableRenderer>(out var renderer)) return;
            var east = new List<BreakableCityProp>();
            var west = new List<BreakableCityProp>();
            foreach (var prop in city.GetComponentsInChildren<BreakableCityProp>())
            {
                if (prop.name != "Breakaway streetlight west" && prop.name != "Breakaway streetlight east") continue;
                var p = prop.transform.position;
                float x = CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, p.x);
                if ((x != 0 && x != 270 && x != -162) || Mathf.Abs(p.z % 73f) > 43f) continue;
                (p.x > x ? east : west).Add(prop);
            }
            void Banners(List<BreakableCityProp> poles, float side)
            {
                if (poles.Count == 0) return;
                geo.SunBanner(side);
                var sail = Save(geo,"Harbour festival banner");
                var bounds = new Bounds(poles[0].transform.position,Vector3.zero);
                foreach (var post in poles)
                {
                    bounds.Encapsulate(Attach(post.transform,sail).bounds);
                    post.visibleParts = post.GetComponentsInChildren<Renderer>();
                }
                var n = renderer.batches.Length;
                Array.Resize(ref renderer.batches,n+1);
                renderer.batches[n] = new CityBreakableRenderer.Batch
                    { mesh = sail, material = _finish, props = poles.ToArray(), bounds = bounds };
            }
            Banners(east,1);
            Banners(west,-1);
        }

        private sealed partial class Geometry
        {
            public void SunBanner(float side)
            {
                _origin = Vector3.zero;
                _facing = side;
                var field = side > 0 ? DeepSea : new Color32(7,21,42,0);
                Block(.55f,5.2f,0,1.24f,.055f,.05f,Ink);
                Block(.55f,3.09f,0,1.24f,.05f,.05f,Ink);
                Block(.61f,4.15f,0,.99f,2.06f,.028f,field);
                for(int i=0; i<16; i++)
                {
                    float y = (i+.5f)/8f-1f;
                    float width = Mathf.Sqrt(1f-y*y)*.79f;
                    Block(.61f,4.28f+y*.395f,0,width,i<6?.026f:.051f,.042f,
                        i>8 ? new Color32(232,46,15,20) : Gold);
                }
                for(int i=0;i<3;i++)
                    Block(.61f,3.8f-i*.098f,0,.78f-i*.135f,.038f,.05f,i==0?Ivory:Surf);
                Block(.61f,5.04f,0,1f,.039f,.048f,Brass);
                Block(.61f,3.24f,0,1f,.033f,.048f,Brass);
            }

            public void AvenueDetails(float x)
            {
                _origin = Vector3.zero;
                _facing = 1;
                bool coast = x == CityRoadNetwork.CoastX;
                var amber = new Color32(228,124,9,85);
                for (float z=-373;z<612;z+=10)
                {
                    if (Mathf.Abs(CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ,z)-z)<11f) continue;
                    if (coast && (z > 495f || (z > -274f && z < -196f))) continue;
                    float center = coast ? 294.67f : x;
                    // Sloped, double-sided amber reflectors between the paint lines.
                    Vector3 a = new(center-.073f,.027f,z-.083f);
                    var w = Vector3.right*.146f;
                    var slope = new Vector3(0,.044f,.062f);
                    var crest = a + slope;
                    Quad(a,crest,crest+w,a+w,amber);
                    Quad(crest,crest+Vector3.forward*.042f,crest+Vector3.forward*.042f+w,crest+w,Ink);
                    var end = a + Vector3.forward*.166f;
                    Quad(crest+Vector3.forward*.042f,end,end+w,crest+Vector3.forward*.042f+w,amber);
                }
                if (coast) return;
                foreach (float crossing in CityRoadNetwork.CrossStreetZ)
                for(int side=-1;side<=1;side+=2)
                for(int approach=-1;approach<=1;approach+=2)
                {
                    float z = crossing + approach * 12.25f;
                    // Painted curb ends and slotted drain covers leave ramps unobstructed.
                    var red = new Color32(92,13,7,0);
                    Block(x+side*9.12f,.085f,z,.235f,.143f,4.65f,red);
                    float drainX = x+side*8.67f;
                    PaintStrip(drainX,z,.45f,1.03f,Ink);
                    for(int slat=0;slat<8;slat++)
                        Block(drainX,.038f,z-.4375f+slat*.125f,.42f,.004f,.051f,new Color32(18,20,20,0));
                }
            }
        }
    }
}
