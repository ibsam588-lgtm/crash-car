using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CarCrash
{
    /// <summary>Small, district-specific details for the street-facing side of downtown shops.</summary>
    internal sealed class CityShopfronts : IDisposable
    {
        private readonly List<Mesh> _meshes = new();
        private readonly Material _finish;

        public CityShopfronts(CityRoadNetwork city)
        {
            var shader = Resources.Load<Shader>("ShopfrontFinish");
            if (shader == null || !shader.isSupported) return;
            var sections = new Dictionary<int, List<CityBuildingProfile>>();
            var terraces = new List<BreakableCityProp>();
            foreach (var shop in city.GetComponentsInChildren<CityBuildingProfile>())
            {
                if (!shop.hasInterior) continue;
                var section = Mathf.FloorToInt((shop.egressLocalPosition.z + 120f) / 160f);
                if (!sections.TryGetValue(section, out var block))
                    sections.Add(section, block = new List<CityBuildingProfile>());
                block.Add(shop);

                if (shop.shop is "WESTSIDE DINER" or "SUNDOWN COFFEE")
                    foreach (var prop in shop.GetComponentsInChildren<BreakableCityProp>())
                        if (prop.name == "Breakaway cafe furniture") terraces.Add(prop);
            }
            if (sections.Count == 0) return;

            _finish = new Material(shader) { name = "Coastal canvas and enamel", enableInstancing = true };
            var geometry = new Geometry();
            foreach (var section in sections)
            {
                foreach (var shop in section.Value) geometry.Facade(shop, city.transform);
                Attach(city.transform, Save(geometry, "Coastal shopfronts " + section.Key));
            }

            var renderer = city.GetComponent<CityBreakableRenderer>();
            if (terraces.Count == 0 || renderer == null) return;
            // Keep the canvas and chair frames on the original movable table. Use the same
            // instance lifecycle as its furniture so the parasol goes with it in a crash.
            geometry.Terrace();
            var mesh = Save(geometry, "Striped diner parasol and chair frames");
            var bounds = new Bounds(terraces[0].transform.position, Vector3.zero);
            foreach (var table in terraces)
            {
                var canopy = Attach(table.transform, mesh);
                bounds.Encapsulate(canopy.bounds);
                table.visibleParts = table.GetComponentsInChildren<Renderer>();
            }
            var batchIndex = renderer.batches.Length;
            Array.Resize(ref renderer.batches, batchIndex + 1);
            renderer.batches[batchIndex] = new CityBreakableRenderer.Batch
            {
                mesh = mesh, material = _finish, bounds = bounds, props = terraces.ToArray()
            };
        }

        private Mesh Save(Geometry geometry, string name)
        {
            var mesh = geometry.Finish(name);
            _meshes.Add(mesh);
            return mesh;
        }

        private Renderer Attach(Transform parent, Mesh mesh)
        {
            var detail = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            detail.transform.SetParent(parent, false);
            detail.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = detail.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _finish;
            return renderer;
        }

        public void Dispose()
        {
            foreach (var mesh in _meshes) Object.Destroy(mesh);
            if (_finish != null) Object.Destroy(_finish);
        }

        private sealed class Geometry
        {
            // Linear RGB and the amount of self-illumination, packed into one vertex stream.
            private static readonly Color32 Ink = new(5, 9, 13, 0);
            private static readonly Color32 Brass = new(147, 75, 22, 0);
            private static readonly Color32 Ivory = new(222, 194, 136, 0);
            private static readonly Color32 Coral = new(178, 15, 9, 0);
            private static readonly Color32 Surf = new(4, 83, 77, 0);
            private static readonly Color32 Gold = new(223, 90, 6, 0);
            private static readonly Color32 Lamp = new(255, 150, 58, 220);
            private static readonly Color32 Ice = new(43, 211, 204, 182);
            private static readonly Color32 Red = new(255, 22, 8, 204);

            private readonly List<Vector3> _points = new(16384);
            private readonly List<Color32> _colors = new(16384);
            private readonly List<int> _indices = new(24576);
            private Vector3 _origin;
            private float _facing;

            // Work in facade coordinates: x projects toward the road, z follows the wall.
            // Both axes rotate for east-side shops so all outward normals keep their winding.
            public void Facade(CityBuildingProfile shop, Transform district)
            {
                _origin = district.InverseTransformPoint(shop.transform.TransformPoint(
                    new Vector3(shop.egressLocalPosition.x + shop.side * .28f, 0f, shop.attendantLocalPosition.z - 1.15f)));
                _facing = -shop.side;
                var length = shop.size.z * .84f;
                HangServiceSign(shop, district);

                if (shop.shop == "HOTEL PALOMA")
                {
                    Marquee(-shop.size.z * .4f * _facing);
                    return;
                }

                var motor = shop.shop == "ELYSIAN MOTOR WORKS";
                var pharmacy = shop.shop == "PALOMA PHARMACY";
                var diner = shop.shop is "WESTSIDE DINER" or "SUNDOWN COFFEE";
                var bakery = shop.shop == "GOLDEN CRUST BAKERY";
                if (motor)
                {
                    // Leave the open service bay clear. Stripes wrap around the canopy edge.
                    var paint = shop.plot % 2 == 0 ? Coral : Surf;
                    Block(1.31f, 3.39f, 0, .05f, .16f, length, paint);
                    Block(1.32f, 3.29f, 0, .07f, .04f, length, Ice);
                    for (var i = -1; i <= 1; i++)
                        Block(.88f, 3.28f, 4.3f * i, .13f, .04f, 2.8f, Lamp);
                }
                else if (!pharmacy)
                {
                    // Warehouses and townhouses on some plots already have a fabric roof.
                    if (!(shop.family is 1 or 5 && shop.plot % 4 == 2))
                    {
                        var fabric = diner ? Coral : bakery ? Gold : Surf;
                        for (var bay = -1; bay <= 1; bay++) Awning(4.3f * bay, fabric);
                    }
                }

                if (!pharmacy && !diner && !(motor && shop.plot % 2 == 0)) return;
                // Check both mounting points against actual poles, palm trunks and fire escapes.
                var offset = shop.plot % 2 == 0 ? 6.15f : -6.15f;
                for (var side = 0; side < 2; side++, offset = -offset)
                {
                    var center = district.TransformPoint(ToDistrict(new Vector3(1.87f, 4.67f, offset)));
                    if (Physics.CheckBox(center, new Vector3(.81f, .79f, .32f),
                        Quaternion.identity, Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore)) continue;
                    Badge(offset, motor, pharmacy);
                    break;
                }
            }

            private void HangServiceSign(CityBuildingProfile shop, Transform district)
            {
                // The baked decals straddle a masonry pier and the empty service bay.
                // Hang them over the side window, independent of the breakable glass.
                foreach (var label in shop.GetComponentsInChildren<TextMesh>())
                {
                    if (label.text is not ("OPEN  /  WELCOME" or "COFFEE  /  FRESH DAILY"
                        or "SERVICE  /  TIRES  /  REPAIR")) continue;
                    var z = -4.3f * _facing;
                    label.transform.position = district.TransformPoint(ToDistrict(new Vector3(.56f, 2.62f, z)));
                    Block(.49f, 2.62f, z, .09f, .40f, 3.26f, Ink);
                    Block(.49f, 2.415f, z, .09f, .025f, 3.26f, Brass);
                    for (var side = -1; side <= 1; side += 2)
                        Block(.49f, 3.06f, z + side * 1.28f, .026f, .5f, .026f, Brass);
                    break;
                }
            }

            private void Awning(float bay, Color32 color)
            {
                const float width = 3.96f / 9;
                for (var i = 0; i < 9; i++)
                {
                    var tint = i % 2 == 0 ? color : Ivory;
                    var z = bay + (i - 4.5f) * width;
                    var a = new Vector3(.14f, 3.26f, z);
                    var b = new Vector3(1.66f, 2.94f, z);
                    var across = Vector3.forward * width;
                    Sheet(a, a + across, b + across, b, tint);
                    // Scalloped valance, with the same dye as the matching roof stripe.
                    var hem = b - Vector3.up * .135f;
                    Sheet(b, b + across, hem + across, hem, tint);
                    Sheet(hem, hem + across, hem + across * .75f - Vector3.up * .074f,
                        hem + across * .25f - Vector3.up * .074f, tint);
                }
            }

            private void Marquee(float fin)
            {
                // Brass fascia, twin neon bands, and an Art Deco crown on the hotel blade.
                Block(1.87f, 3.05f, 0, .08f, .39f, 4.9f, Brass);
                Block(1.92f, 3.05f, 0, .04f, .29f, 4.9f, Ink);
                for (var side = -1; side <= 1; side += 2)
                {
                    Block(1.95f, 3.05f + side * .09f, 0, .04f, .04f, 4.93f, Lamp);
                    Block(1f, 3.05f, side * 2.42f, 1.88f, .26f, .06f, Brass);
                    Block(1f, 3.05f, side * 2.46f, 1.88f, .065f, .04f, Lamp);
                    Block(1.30f, 3.36f, side * 4.65f, .06f, .065f, 4.4f, Lamp);
                    Block(.8f + side * .71f, 7.7f, fin, .085f, 5.06f, .33f, Lamp);
                }
                for (var i = -2; i <= 2; i++)
                {
                    var height = 1.15f - .32f * Mathf.Abs(i);
                    Block(.8f + i * .27f, 10.18f + height * .5f, fin, .20f, height, .23f,
                        i % 2 == 0 ? Brass : Lamp);
                }
                for (var i = -6; i <= 6; i++)
                    Block(1.66f, 2.86f, i * .35f, .10f, .055f, .10f, Lamp);
            }

            private void Badge(float z, bool workshop, bool pharmacy)
            {
                var light = pharmacy ? Ice : workshop ? Lamp : Red;
                var center = new Vector3(1.87f, 4.67f, z);
                Block(.78f, 4.67f, z, 1.40f, .13f, .10f, Ink);
                const int sides = 20;
                for (var i = 0; i < sides; i++)
                {
                    var a = Radial(i, sides);
                    var b = Radial(i + 1, sides);
                    var front = center + Vector3.forward * .09f;
                    var back = center - Vector3.forward * .09f;
                    Quad(front + a * .71f, back + a * .71f, back + b * .71f, front + b * .71f, Ink);
                    Triangle(front, front + a * .64f, front + b * .64f, Ink);
                    Triangle(back, back + b * .64f, back + a * .64f, Ink);
                    Quad(front + a * .64f, front + a * .71f, front + b * .71f, front + b * .64f, light);
                    Quad(back + b * .64f, back + b * .71f, back + a * .71f, back + a * .64f, light);
                }
                if (pharmacy)
                {
                    Block(center.x, center.y, z, .26f, .95f, .215f, light);
                    Block(center.x, center.y, z, .95f, .26f, .21f, light);
                }
                else if (workshop)
                {
                    for (var i = 0; i < 5; i++)
                    {
                        var spoke = Radial(i, 5);
                        var edge = new Vector3(-spoke.y, spoke.x, 0);
                        var a = center + spoke * .09f;
                        var b = center + spoke * .64f;
                        Sheet(a - edge * .07f, b - edge * .12f, b + edge * .02f, a + edge * .07f, light, .11f);
                    }
                }
                else
                {
                    // Diner coffee cup, handle and saucer.
                    Block(center.x, center.y - .055f, z, .57f, .35f, .22f, Lamp);
                    Block(center.x, center.y - .32f, z, .76f, .055f, .22f, Lamp);
                    Block(center.x + .45f, center.y, z, .06f, .22f, .22f, Lamp);
                    for (var i = -1; i <= 1; i += 2)
                    {
                        Block(center.x + .35f, center.y + i * .09f, z, .17f, .055f, .22f, Lamp);
                        Block(center.x + i * .11f, center.y + .32f, z, .05f, .20f, .22f, Red);
                    }
                }
            }

            private static Vector3 Radial(int index, int count)
            {
                var angle = Mathf.PI * 2f * index / count;
                return new Vector3(Mathf.Cos(angle), Mathf.Sin(angle), 0);
            }

            public void Terrace()
            {
                _origin = Vector3.zero;
                _facing = 1;
                Block(0, 1.20f, 0, .048f, 2.40f, .048f, Brass);
                Block(0, .035f, 0, .45f, .07f, .45f, Ink);
                for (var side = -1; side <= 1; side += 2)
                for (var leg = -1; leg <= 1; leg += 2)
                {
                    Block(side * .17f, .19f, leg * .59f, .035f, .38f, .035f, Ink);
                    Block(side * .17f, .23f, leg * .90f, .035f, .46f, .035f, Ink);
                }
                var tip = Vector3.up * 2.36f;
                const int panels = 12;
                for (var i = 0; i < panels; i++)
                {
                    var tint = i % 2 == 0 ? Coral : Ivory;
                    var a = Radial(i, panels);
                    var b = Radial(i + 1, panels);
                    var left = new Vector3(a.x * .97f, 2.02f, a.y * .97f);
                    var right = new Vector3(b.x * .97f, 2.02f, b.y * .97f);
                    Triangle(tip, right, left, tint);
                    Triangle(tip, left, right, tint);
                    Sheet(left, right, right - Vector3.up * .12f, left - Vector3.up * .12f, tint);
                }
            }

            private Vector3 ToDistrict(Vector3 v) => _origin + new Vector3(v.x * _facing, v.y, v.z * _facing);

            private void Block(float x, float y, float z, float w, float h, float d, Color32 color)
            {
                var size = new Vector3(w, h, d);
                var a = new Vector3(x, y, z) - size * .5f;
                var b = a + Vector3.right * w;
                var c = b + Vector3.up * h;
                var e = a + Vector3.up * h;
                var f = Vector3.forward * d;
                Quad(e, c, b, a, color);
                Quad(a + f, b + f, c + f, e + f, color);
                Quad(a, b, b + f, a + f, color);
                Quad(e + f, c + f, c, e, color);
                Quad(a, a + f, e + f, e, color);
                Quad(b + f, b, c, c + f, color);
            }

            private void Sheet(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color, float offset = 0f)
            {
                var normal = Vector3.forward * offset;
                Quad(a + normal, b + normal, c + normal, d + normal, color);
                Quad(d - normal, c - normal, b - normal, a - normal, color);
            }

            private void Triangle(Vector3 a, Vector3 b, Vector3 c, Color32 color)
            {
                var i = _points.Count;
                _points.Add(ToDistrict(a));
                _points.Add(ToDistrict(b));
                _points.Add(ToDistrict(c));
                _colors.Add(color);
                _colors.Add(color);
                _colors.Add(color);
                _indices.Add(i);
                _indices.Add(i + 1);
                _indices.Add(i + 2);
            }

            private void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 color)
            {
                var i = _points.Count;
                Triangle(a, b, c, color);
                _points.Add(ToDistrict(d));
                _colors.Add(color);
                _indices.Add(i);
                _indices.Add(i + 2);
                _indices.Add(i + 3);
            }

            public Mesh Finish(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_points);
                mesh.SetColors(_colors);
                mesh.SetTriangles(_indices, 0);
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                _points.Clear();
                _colors.Clear();
                _indices.Clear();
                return mesh;
            }
        }
    }
}
