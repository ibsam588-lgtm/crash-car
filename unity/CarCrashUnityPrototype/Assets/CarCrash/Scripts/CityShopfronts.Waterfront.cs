using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    // Decorative additions to the baked coastline. Keep the road clear and use the
    // same vertex-colour material and mesh lifetime as the downtown shopfronts.
    internal sealed partial class CityShopfronts
    {
        // Older baked scenes have 8 m parking dividers across a live traffic lane.
        // Move only these box ends to the shoulder, never change a shared mesh asset.
        private void AlignParking(Transform root)
        {
            var points = new List<Vector3>();
            for (int section = -3; section <= 4; section++)
            {
                var tile = root.Find("CityBatch_M_City_Aged_White_Paint_1_" + section);
                if (tile == null || !tile.TryGetComponent<MeshFilter>(out var filter)) continue;
                var source = filter.sharedMesh;
                if (source == null || !source.isReadable) continue;
                source.GetVertices(points);
                bool changed = false;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    if (Mathf.Abs(Mathf.Abs(p.x - 299f) - 4f) > .001f || Mathf.Abs(p.y - .022f) > .008f) continue;
                    var row = Mathf.Round((p.z + 341f) / 37f);
                    if (Mathf.Abs(p.z + 341f - 37f * row) > .065f) continue;
                    p.x = p.x < 299 ? 302.75f : 305.25f;
                    points[i] = p;
                    changed = true;
                }
                if (!changed) continue;
                var mesh = UnityEngine.Object.Instantiate(source);
                mesh.SetVertices(points);
                mesh.UploadMeshData(true);
                filter.sharedMesh = mesh;
                _meshes.Add(mesh);
            }
        }

        private void DressCoast(CityRoadNetwork city, Geometry geo)
        {
            var root = city.transform;
            var landmarks = root.Find("Explorable landmarks");
            if (landmarks == null) return;
            AlignParking(root);
            var binding = city.GetComponent<CitySignFont>();
            void Sign(string title, Vector3 center, float width, float yaw = 0f)
            {
                if (binding == null || binding.font == null || binding.material == null) return;
                var label = new GameObject(title, typeof(TextMesh));
                label.transform.SetParent(root, false);
                label.transform.localPosition = center;
                label.transform.localRotation = Quaternion.Euler(0, yaw, 0);
                var text = label.GetComponent<TextMesh>();
                text.font = binding.font;
                text.anchor = TextAnchor.MiddleCenter;
                text.alignment = TextAlignment.Center;
                text.fontSize = 72;
                text.characterSize = .2f;
                text.text = title;
                text.color = new Color(1f, .95f, .79f);
                var mesh = label.GetComponent<MeshRenderer>();
                mesh.sharedMaterial = binding.material;
                var size = mesh.bounds.size;
                label.transform.localScale = Vector3.one * (width / Mathf.Max(.1f, size.x, size.z));
            }
            void SolidFooting(string name, Vector3 position, Vector3 size)
            {
                var post = new GameObject(name, typeof(BoxCollider));
                post.transform.SetParent(root, false);
                post.transform.localPosition = position;
                post.GetComponent<BoxCollider>().size = size;
            }

            for (int section = 0; section < 10; section++)
            {
                geo.Promenade(section);
                Attach(root, Save(geo, "Ocean drive " + section));
            }

            geo.Harbour();
            Attach(root, Save(geo, "Harbour arrivals and clubhouse"));
            Sign("S U N S E T   M A R I N A", new Vector3(296, 7.35f, 520.66f), 12.2f);
            Sign("C O A S T   D R I V E", new Vector3(296, 7.35f, 521.34f), 11f, 180);
            Sign("YACHT  CLUB", new Vector3(286, 4.08f, 571.46f), 6.7f);
            foreach (float x in new[] { 283.6f, 308.4f })
                SolidFooting("Harbour gateway footing", new Vector3(x, 3.6f, 521), new Vector3(.68f, 7.2f, .76f));

            geo.Boardwalk();
            Attach(root, Save(geo, "Vista surf shops"));
            for (var i = 0; i < 4; i++)
                Sign(i switch { 0 => "SURF RENTALS", 1 => "GELATO", 2 => "BEACH CLUB", _ => "JUICE BAR" },
                    new Vector3(302.57f, 2.6f, -254 + i * 15), 3.1f, 90);

            // The denser crowns and nautical banners share the breakable trunk.
            // Instanced trees and fallen physics props must use the same mesh.
            var batcher = city.GetComponent<CityBreakableRenderer>();
            if (batcher == null) return;
            var trees = new List<BreakableCityProp>();
            ReplantPalms(batcher, trees);
            if (trees.Count == 0) return;
            geo.PalmPennant();
            var pennant = Save(geo, "Waterfront pennant");
            var bounds = new Bounds(trees[0].transform.position, Vector3.zero);
            foreach (var tree in trees)
            {
                bounds.Encapsulate(Attach(tree.transform, pennant).bounds);
                tree.visibleParts = tree.GetComponentsInChildren<Renderer>();
            }
            var n = batcher.batches.Length;
            Array.Resize(ref batcher.batches, n + 1);
            batcher.batches[n] = new CityBreakableRenderer.Batch
                { mesh = pennant, material = _finish, props = trees.ToArray(), bounds = bounds };
        }

        private sealed partial class Geometry
        {
            private static readonly Color32 Pine = new(8, 10, 4, 0);
            private static readonly Color32 DeepSea = new(3, 26, 32, 0);
            private static readonly Color32 Teak = new(103, 47, 19, 0);
            private static readonly Color32 SunBleached = new(155, 152, 126, 0);
            private static readonly Color32 Honey = new(188, 107, 9, 0);
            private readonly System.Random _coastSeed = new(752);
            private float Jitter() => (float)_coastSeed.NextDouble();

            // Blue-green agaves with shaded bases and tapering, recurved tips.
            private void Rosette(Vector3 foot, float height, int blades, bool blooms)
            {
                var shade = new Color32(3, 12, 7, 0);
                for (int i = 0; i < blades; i++)
                {
                    float theta = i * 2.4f + Jitter() * .35f;
                    float age = (i + .5f) / blades;
                    var radial = new Vector3(Mathf.Cos(theta), 0, Mathf.Sin(theta));
                    var wing = Vector3.Cross(radial, Vector3.up) * (height * (.058f + Jitter() * .053f));
                    var reach = height * (.15f + .85f * age);
                    var rise = height * (1f - .84f * age + Jitter() * .19f);
                    var tip = foot + radial * reach + Vector3.up * rise;
                    var middle = foot + radial * reach * .32f + Vector3.up * (rise * .52f + height * .15f);
                    var bend = foot + radial * reach * .74f + Vector3.up * (rise * .85f + height * .14f);
                    var green = i % 4 == 0 ? new Color32(37, 65, 16, 0) :
                        i % 2 == 0 ? new Color32(13, 43, 33, 0) : new Color32(7, 29, 16, 0);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        int start = _points.Count;
                        var wide = wing * side;
                        var ridge = (wing * .67f + radial * height * .042f) * side;
                        Triangle(foot, middle + wide, middle - wide, green);
                        _colors[start] = shade;
                        _points.Add(ToDistrict(bend + ridge));
                        _points.Add(ToDistrict(bend - ridge));
                        _points.Add(ToDistrict(tip));
                        _colors.Add(green);
                        _colors.Add(Color32.Lerp(green, shade, .27f));
                        _colors.Add(Color32.Lerp(green, new Color32(76, 94, 23, 0), .35f));
                        _indices.Add(start + 1); _indices.Add(start + 3); _indices.Add(start + 4);
                        _indices.Add(start + 1); _indices.Add(start + 4); _indices.Add(start + 2);
                        _indices.Add(start + 3); _indices.Add(start + 5); _indices.Add(start + 4);
                    }
                    if (!blooms || i % 4 != 1) continue;
                    // Small orange and gold bird-of-paradise sprays.
                    var basePoint = bend + Vector3.up * .04f;
                    var blossom = basePoint + radial * .19f + Vector3.up * .085f;
                    var crown = basePoint + Vector3.up * .22f + radial * .085f;
                    Sheet(bend - wing * .34f, basePoint, blossom, bend + wing * .34f, Coral);
                    Sheet(basePoint - wing * .31f, crown, crown + radial * .058f, basePoint + wing * .31f, Gold);
                }
            }

            public void PalmPennant()
            {
                _origin = Vector3.zero;
                _facing = 1;
                // Saltwater pennants hang from a bracket just below the crown.
                Block(-.51f, 5.46f, 0, 1.42f, .06f, .06f, Ink);
                Block(-.72f, 4.15f, .02f, .9f, 2.56f, .035f, Surf);
                for (int stripe = 0; stripe < 3; stripe++)
                    Block(-.72f, 3.04f + stripe * .18f, .02f, .92f, .065f, .05f, Ivory);
                for (var side = -1; side <= 1; side += 2)
                {
                    float z = .02f + .028f * side;
                    var a = new Vector3(-1.08f, 3.93f, z);
                    var b = new Vector3(-.42f, 3.93f, z);
                    var c = new Vector3(-.83f, 5.12f, z);
                    Triangle(a, b, c, Ivory);
                    Triangle(c, b, a, Ivory);
                }
            }
            private void PaintStrip(float x, float z, float width, float length, Color32 paint)
            {
                var a = new Vector3(x - width * .5f, .034f, z - length * .5f);
                var b = a + Vector3.forward * length;
                Quad(a, b, b + Vector3.right * width, a + Vector3.right * width, paint);
            }

            public void Promenade(int section)
            {
                _origin = Vector3.zero;
                _facing = 1;
                var start = -385 + 100 * section;
                for (int row = 0; row < 20; row++)
                {
                    float z = start + row * 5 + 2.5f;
                    if (Mathf.Abs(CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, z) - z) < 9f) continue;
                    if (z > -274 && z < -196 || z > 518 && z < 593) continue;
                    float stop = z == 497.5f ? 1.15f : 5f;
                    PaintStrip(294.52f, z - 2.5f + stop*.5f, .11f, stop, Honey);
                    PaintStrip(294.82f, z - 2.5f + stop*.5f, .11f, stop, Honey);
                    PaintStrip(287.7f, z, .125f, 5, SunBleached);
                    PaintStrip(301.75f, z, .125f, 5, SunBleached);
                    PaintStrip(302.25f, z, .38f, 4.85f, Surf);
                    PaintStrip(299.88f, z, .11f, 1.6f, SunBleached);
                }
                // Alternate flowering coastal beds with clear access gaps to the sand.
                for (var side = 0; side < 2; side++)
                for (int i = 0; i < 5; i++)
                {
                    float z = start + 10 + i * 20 + (side == 0 ? 0 : 5);
                    float x = side == 0 ? 284.4f : 306.9f;
                    if (Mathf.Abs(CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, z) - z) < 12) continue;
                    if (z > -276 && z < -192 || z >= 569 && z <= 587 && side == 0 ||
                        z > 513 && side == 1 && (Mathf.Abs(z-530)<7 || Mathf.Abs(z-565)<7 || Mathf.Abs(z-598)<7)) continue;
                    if (side == 0 && Mathf.Abs(z - 150) < 9) continue;
                    float length = 7.5f + 3.1f * Jitter();
                    Block(x, .07f, z, 2.66f, .096f, length, SunBleached);
                    Block(x, .119f, z, 2.36f, .013f, length - .28f, Pine);
                    for (int j = 0; j < 12; j++)
                    {
                        float px = x + (j%2 == 0 ? .49f : -.49f);
                        float pz = z - length * .46f + length * j / 12f;
                        Rosette(new Vector3(px, .13f, pz), .54f + Jitter() * .64f, 12, j%3==1);
                    }
                }

                // Give the beach an irregular dune edge with gaps along both promenades.
                if (start > 490) return;
                for (int j=0; j<16; j++)
                {
                    var z = start + j * 6 + Jitter() * 3;
                    if (z > 493 || (z > -270 && z < -201 && j % 3 == 0)) continue;
                    var foot = new Vector3(313 + Jitter()*9, -.035f, z);
                    for (int k=0; k<3; k++)
                        Rosette(foot + new Vector3(k*1.13f,0,Jitter()*2), .84f + Jitter() * 1.42f, 13, k==1);
                }
            }

            public void Harbour()
            {
                _facing = 1;
                _origin = Vector3.zero;
                // The tall gateway sits beyond the intersection, outside the shoulders.
                for (int side=-1; side<=1; side+=2)
                {
                    float x = 296 + side * 12.4f;
                    Block(x, 3.56f, 521, .53f, 7.12f, .68f, DeepSea);
                    Block(x, .55f, 521, .68f, 1.1f, .76f, SunBleached);
                    Block(x, 3.97f, 520.64f, .1f, 5.38f, .04f, Ice);
                    Block(x, 7.41f, 521, .58f, 1.48f, .68f, Teak);
                    for(int i = 0; i<8; i++)
                        Block(296 + side * (7.74f + i*.58f), 7.36f, 521, .35f, 1f, .24f, Teak);
                    for(int i=0;i<5;i++)
                        Rosette(new Vector3(x + (Jitter()-.5f),.13f,518+i*.52f),1.36f,15,i%2==0);
                }
                Block(296, 6.78f, 521, 25.7f, .26f, .61f, DeepSea);
                Block(296, 7.99f, 521, 26.1f, .22f, .83f, DeepSea);
                Block(296, 7.37f, 521, 14.2f, 1.62f, .63f, DeepSea);
                Block(296, 6.58f, 521, 14.4f, .085f, .7f, Lamp);
                Block(296, 8.18f, 521, 14.4f, .085f, .7f, Ivory);

                // Boardwalk crossing and textured pedestrian edge.
                for(int i=0;i<16;i++)PaintStrip(287.9f+i*.98f,499.3f,.48f,3.3f,SunBleached);
                PaintStrip(294.98f,496.35f,15.4f,.34f,SunBleached);
                for(int i=0;i<15;i++)
                {
                    float z = 522 + i*5;
                    PaintStrip(302.45f,z,.16f,4.82f,Surf);
                    PaintStrip(302.91f,z,.16f,4.82f,Surf);
                    if(z<571)PaintStrip(289.9f,z,.14f,4.8f,Surf);
                }

                // Retrofit the blank office with a glazed club room, a timber screen
                // and a second level. Its footprint stays inside the original shell.
                Block(286, 4.43f, 578, 11.1f, .26f, 13.25f, Ivory);
                Block(286, 4.07f, 571.75f, 10.24f, .84f, .55f, DeepSea);
                Block(286, 3.48f, 571.52f, 10.75f, .26f, 1.9f, Teak);
                Block(286, 3.37f, 570.55f, 10.75f, .07f, .07f, Lamp);
                Block(286, 1.83f, 571.93f, 9.53f, 2.94f, .1f, DeepSea);
                for (int i=0; i<8; i++)
                {
                    var x = 281.91f + i * 1.17f;
                    Block(x, 1.88f, 571.83f, 1.09f, 2.7f, .12f,
                        i % 3 == 1 ? new Color32(13,47,57,0) : new Color32(7,26,41,0));
                    Block(x, 2.9f, 571.75f, 1.11f, .055f, .05f, Brass);
                }
                Block(285.5f, 6.06f, 578, 8.88f, 3.1f, 10.4f, DeepSea);
                Block(285.5f, 7.73f, 578, 10.8f, .31f, 12.35f, Ivory);
                Block(285.5f, 7.49f, 578, 10.5f, .17f, 12.16f, Teak);
                for(int i=0;i<7;i++)
                {
                    Block(281.85f + i*1.22f,6.15f,572.75f,1.12f,2.15f,.12f,new Color32(13,43,57,0));
                    Block(289.98f,6.14f,573.7f+i*1.41f,.12f,2.14f,1.3f,new Color32(18,55,62,0));
                }
                for(int i=0;i<20;i++)
                    Block(281.19f+i*.45f, 6.12f,572.46f,.07f,2.85f,.22f,Teak);
                for(int i=0;i<12;i++)Block(291.22f,2.05f,572.5f+i,.18f,4.04f,.103f,Teak);
                Block(284.4f,8.42f,579,2.4f,1.14f,2.7f,SunBleached);
                Block(288.2f,9.9f,579,.082f,5.4f,.082f,Ink);
                Block(288.2f,11.03f,579,2.35f,.135f,.18f,Ivory);
                Sheet(new(288.2f,12.54f,579),new(290.55f,12.2f,579.55f),new(290.55f,11.04f,579.55f),
                    new(288.2f,11.38f,579),Coral);
                for(int i=0;i<9;i++)
                    Rosette(new Vector3(281.45f+i*1.1f,.04f,571.35f),.78f+Jitter()*.45f,13,i%2==1);
            }

            public void Boardwalk()
            {
                _origin = Vector3.zero;
                _facing = 1;
                for (int i = 0; i < 4; i++) Kiosk(i, -254 + i * 15);
                BeachFacilities();
                // Deck seams and contrasting inlays along the edge of the timber walk.
                for (int i = 0; i < 150; i++)
                    PaintStrip(295.85f,-272.25f + i*.5f,24.5f,.024f,new Color32(33,15,6,0));
                for (int side = -1; side <= 1; side += 2)
                    PaintStrip(294.6f + side * 5.5f,-235,.14f,74,Ivory);
            }
        }
    }
}
