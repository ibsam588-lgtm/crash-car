using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CarCrash
{
    /// <summary>Small, district-specific details for the street-facing side of downtown shops.</summary>
    internal sealed partial class CityShopfronts : IDisposable
    {
        private readonly List<Mesh> _meshes = new();
        private readonly Material _finish;

        public CityShopfronts(CityRoadNetwork city)
        {
            var shader = Resources.Load<Shader>("ShopfrontFinish");
            if (shader == null || !shader.isSupported) return;
            var sections = new Dictionary<Vector2Int, List<CityBuildingProfile>>();
            var terraces = new List<BreakableCityProp>();
            foreach (var shop in city.GetComponentsInChildren<CityBuildingProfile>())
            {
                if (!shop.hasInterior) continue;
                var position = city.transform.InverseTransformPoint(shop.transform.TransformPoint(shop.egressLocalPosition));
                var section = new Vector2Int(Mathf.RoundToInt(position.x / 54f), Mathf.FloorToInt((position.z + 120f) / 112f));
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
            DressCoast(city, geometry);
            DressStreets(city, geometry);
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
            if (_palmLeaves != null) Object.Destroy(_palmLeaves);
        }

        private sealed partial class Geometry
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
                Outfit(shop);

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
                        var fabric = shop.shop switch
                        {
                            "WESTSIDE DINER" => Coral,
                            "SUNDOWN COFFEE" => new Color32(63, 30, 17, 0),
                            "VINYL & CO." => new Color32(42, 19, 55, 0),
                            "COMMON THREAD" => Ink,
                            _ => bakery ? Gold : Surf
                        };
                        for (var bay = -1; bay <= 1; bay++)
                        {
                            if (bakery || shop.shop is "WESTSIDE DINER" or "PACIFIC FRESH MARKET")
                                Awning(4.3f * bay, fabric);
                            else
                            {
                                var z = 4.3f * bay;
                                Sheet(new(.12f, 3.26f, z-1.98f), new(.12f, 3.26f, z+1.98f),
                                    new(1.67f, 3f, z+1.98f), new(1.67f, 3f, z-1.98f), fabric);
                                Block(1.67f, 2.93f, z, .045f, .16f, 3.96f, fabric);
                                Block(1.67f, 2.85f, z, .05f, .028f, 3.96f, Ivory);
                            }
                        }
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
                    label.transform.position = district.TransformPoint(ToDistrict(new Vector3(.56f, 2.47f, z)));
                    Block(.49f, 2.47f, z, .09f, .40f, 3.26f, Ink);
                    Block(.49f, 2.265f, z, .09f, .025f, 3.26f, Brass);
                    for (var side = -1; side <= 1; side += 2)
                        Block(.49f, 2.99f, z + side * 1.28f, .026f, .65f, .026f, Brass);
                    break;
                }
            }

            private void Outfit(CityBuildingProfile shop)
            {
                var eatery = shop.shop is "WESTSIDE DINER" or "SUNDOWN COFFEE" or "GOLDEN CRUST BAKERY";
                var service = shop.shop == "ELYSIAN MOTOR WORKS";
                var accent = shop.shop switch
                {
                    "PALOMA PHARMACY" => Ice,
                    "VINYL & CO." => new Color32(227, 78, 128, 100),
                    "WESTSIDE DINER" => new Color32(246, 62, 18, 124),
                    "PACIFIC FRESH MARKET" => new Color32(101, 183, 44, 80),
                    _ => new Color32(231, 134, 42, 93)
                };

                // The existing fascia is much wider than the lettering. Pinstripe its edges
                // and use paired corner markers to carry each shop's colour down the block.
                for (var end = -1; end <= 1; end += 2)
                {
                    var length = shop.size.z * .82f;
                    Block(.785f, 3.92f + end * .335f, 0, .032f, .027f, length, accent);
                    for (var n = 0; n < 3; n++)
                        Block(.786f, 3.92f, end * (length * .5f - .24f - n * .15f),
                            .035f, .33f - n * .085f, .055f, accent);
                }

                var width = shop.size.z * .5f;
                if (eatery || shop.shop is "VINYL & CO." or "HOTEL PALOMA")
                    SeasidePrint(width, -_facing, shop.plot, accent);
                else
                    ServiceDoor(width, -_facing, service ? Surf : Ink);
                if ((shop.plot & 1) == 0 && !eatery)
                    SeasidePrint(width, _facing, shop.plot + 1, accent);
                else
                    ServiceDoor(width, _facing, shop.family is 1 or 5 ? Surf : Ink);

                // Room-by-room blinds sit behind the window lintel and above the sill.
                var wide = shop.family is 2 or 6;
                var count = wide ? 3 : shop.family is 0 or 5 ? 4 : 5;
                var spacing = wide ? 4f : count == 4 ? 3.35f : 2.7f;
                var step = wide ? 3.55f : shop.family == 0 ? 3.1f : 2.8f;
                for (var y = 4.9f; y < shop.size.y - 1; y += step)
                for (var window = 0; window < count; window++)
                {
                    var roll = Mathf.Abs(Mathf.RoundToInt(y * 21f) + window * 13 + shop.plot * 7) % 11;
                    if (roll < 5) continue;
                    var z = (window - (count - 1) * .5f) * spacing;
                    var drop = .15f + .18f * (roll - 5);
                    var span = wide ? 2.62f : 1.08f;
                    var canvas = roll % 3 == 0 ? new Color32(69, 74, 68, 7) : new Color32(128, 104, 76, 26);
                    Front(-.085f, y + .76f - drop * .5f, z, drop, span, canvas);
                    Front(-.079f, y + .76f - drop, z, .036f, span, Ink);
                }

                // Keep the panes, exits and vehicle path open. Everything below hangs from
                // the ceiling, sits on an existing counter, or is fastened to a solid wall.
                for (var bay = -1; bay <= 1; bay++)
                {
                    var z = bay * 4.3f;
                    if (!service)
                    {
                        var drop = eatery ? .24f : 0f;
                        Block(-1.1f, 2.87f - drop * .5f, z, .027f, .55f + drop, .027f, Ink);
                        Pendant(-1.1f, z, drop, eatery ? Brass : Ink);
                    }
                    Block(-6.47f, 2.9f, z, .12f, .057f, 3.4f, service ? Ice : Lamp);
                }
                for (var side = -1; side <= 1; side += 2)
                {
                    var z = side * 5.26f;
                    Block(-7f, 1.73f, z, .11f, 2.35f, 2.04f, Brass);
                    Front(-6.93f, 1.73f, z, 2.18f, 1.88f, Ink);
                    Front(-6.9f, 2.5f, z, .13f, 1.4f, accent);
                    for (var row = 0; row < 6; row++)
                    {
                        var y = 2.18f - row * .236f;
                        var length = .57f + ((row + side + 2) * 3 % 5) * .1f;
                        Front(-6.9f, y, z + .71f - length * .5f, .04f, length, Ivory);
                        Front(-6.9f, y, z - .61f, .061f, .19f, accent);
                    }
                }
                // Product sleeves on the existing stock, with a recessed warm strip beneath
                // each shelf. Flat faces keep this detail to two small quads per product.
                for (var tier = 0; tier < 3; tier++)
                {
                    var y = .58f + .56f * tier;
                    Front(-6.574f, y, 0, .026f, 7.46f, new Color32(211, 119, 46, 112));
                    for (var pack = 0; pack < 10; pack++)
                    {
                        var z = (-3.4f + pack * .74f) * _facing;
                        var span = .255f + pack % 3 * .055f;
                        Front(-6.625f, y + .165f, z, .115f, span, pack % 3 == 1 ? Ink : Ivory);
                        Front(-6.617f, y + .165f, z, .042f, span * .58f, pack % 3 == 1 ? accent : Ink);
                    }
                }
                if (service) return;
                Block(-5.25f, 1.106f, 0, .037f, .052f, 2.98f, Lamp);
                Block(-5.25f, .273f, 0, .037f, .082f, 2.98f, Brass);
                if (shop.shop is "WESTSIDE DINER" or "HOTEL PALOMA")
                {
                    // The bare return wall is especially visible through the open exit bay.
                    // Extend the booth colour around the room and hang framed travel prints.
                    var inner = (width - .17f) * _facing;
                    Block(-3.72f, .62f, inner, 6.4f, .91f, .054f, new Color32(68, 16, 12, 0));
                    Block(-3.72f, 1.09f, inner, 6.4f, .052f, .083f, Brass);
                    for (var print = 0; print < 3; print++)
                    {
                        var x = -1.74f - 1.87f * print;
                        Block(x, 2.04f, inner, 1.44f, 1.13f, .092f, Ink);
                        Block(x, 2.04f, inner - .054f * _facing, 1.37f, 1.06f, .026f, Ivory);
                        Block(x, 2.04f, inner - .074f * _facing, 1.18f, .87f, .021f, print == 1 ? Gold : Surf);
                        var plane = inner - .092f * _facing;
                        var hill = new Vector3(x + (print - 1) * .22f, 2.31f, plane);
                        var shore = new Vector3(x, 1.61f, plane);
                        Triangle(shore - Vector3.right * (.59f * _facing), hill, shore + Vector3.right * (.59f * _facing), Ink);
                    }
                    for (var seat = 0; seat < 3; seat++)
                    {
                        var z = (-4.5f + seat * 1.6f) * _facing;
                        Block(-1.8f, .87f, z, .12f, .19f, .12f, Ivory);
                        Block(-1.8f, .89f, z + .18f, .085f, .23f, .085f, Coral);
                        Block(-1.8f, 1.02f, z + .18f, .039f, .06f, .039f, Ivory);
                    }
                }
            }

            private void Front(float x, float y, float z, float height, float span, Color32 tint)
            {
                var point = new Vector3(x, y - height * .5f, z - span * .5f);
                var up = Vector3.up * height;
                var along = Vector3.forward * span;
                Quad(point, point + up, point + up + along, point + along, tint);
            }

            private void Pendant(float x, float z, float drop, Color32 shade)
            {
                var center = new Vector3(x, 2.45f - drop, z);
                for (var n = 0; n < 10; n++)
                {
                    var a = Radial(n, 10);
                    var b = Radial(n + 1, 10);
                    var p = new Vector3(a.x, 0, a.y);
                    var q = new Vector3(b.x, 0, b.y);
                    var top = center + Vector3.up * .2f;
                    Quad(center + .28f * p, top + .076f * p, top + .076f * q, center + .28f * q, shade);
                    Triangle(center - Vector3.up * .092f, center + .28f * p, center + .28f * q, Lamp);
                }
            }

            private void ServiceDoor(float wall, float side, Color32 paint)
            {
                var z = (wall + .035f) * side;
                Block(-3.9f, .38f, z, 7.55f, .57f, .09f, new Color32(52, 46, 38, 0));
                Block(-3.8f, 1.34f, z, 1.72f, 2.47f, .14f, Ink);
                Block(-3.8f, 1.32f, z + .073f * side, 1.53f, 2.32f, .048f, paint);
                Block(-3.23f, 1.22f, z + .125f * side, .21f, .054f, .062f, Brass);
                for (var n = 0; n < 8; n++)
                    Block(-3.8f, 1.72f + n * .061f, z + side * .112f, 1.02f, .037f, .052f, new Color32(45, 49, 48, 0));
                Block(-3.8f, 2.79f, z, .88f, .18f, .51f, Ink);
                Block(-3.8f, 2.711f, z + .166f * side, .65f, .088f, .2f, Lamp);
                Block(-.59f, 1.9f, z, .115f, 3.62f, .15f, Brass);
            }

            // Paint the alley wall in layers, with the horizon running down the block.
            // A single-sided print shares the opaque shop mesh and casts no extra decals.
            private void SeasidePrint(float wall, float side, int seed, Color32 accent)
            {
                Vector3 At(float x, float y, int layer) => new(-3.56f + side * x, y, (wall + .02f + .006f * layer) * side);
                void Band(float left, float right, float low, float high, int layer, Color32 paint)
                    => Quad(At(left, low, layer), At(right, low, layer), At(right, high, layer), At(left, high, layer), paint);
                var skyline = _facing < 0;
                var sky = skyline ? new Color32(77, 41, 55, 0) : new Color32(64, 114, 121, 0);
                var water = skyline ? new Color32(6, 12, 26, 0) : new Color32(7, 39, 46, 0);
                Band(-3.39f, 3.39f, .25f, 3.57f, 0, Ink);
                Band(-3.32f, 3.32f, .33f, 3.49f, 1, sky);
                var sun = skyline ? 1.25f : seed % 3 == 0 ? .2f : -.84f;
                for (var i = 0; i < 36; i++)
                {
                    var a = Radial(i, 36);
                    var b = Radial(i + 1, 36);
                    Triangle(At(sun, 2.02f, 2), At(sun + a.x * 1.25f, 2.02f + a.y * 1.25f, 2),
                        At(sun + b.x * 1.25f, 2.02f + b.y * 1.25f, 2), seed % 2 == 0 ? Coral : Gold);
                }
                for (var i = 0; i < 3; i++)
                    Band(sun - 1.26f, sun + 1.26f, 1.59f + i * .18f, 1.64f + i * .18f, 3, sky);
                Band(-3.32f, 3.32f, .33f, 1.43f, 4, water);
                if (skyline)
                {
                    // Across the avenue the coastline gives way to a city at dusk.
                    var twilight = new Color32(19, 16, 33, 0);
                    for (var tower = 0; tower < 13; tower++)
                    {
                        var x = -3.1f + tower * .51f;
                        var high = 1.57f + ((seed + tower * 5) % 7) * .24f * (tower < 7 ? 1f : .46f);
                        Band(x - .22f, x + .22f, 1.37f, high, 5, twilight);
                        Band(x - .12f, x + .08f, high, high + .12f, 5, twilight);
                        for (var floor = 1; floor <= 3; floor++)
                            Band(x - .14f, x + .05f, high - .09f * floor, high - .09f * floor + .025f, 6, accent);
                        var low = 1.24f - (high - 1.57f) * .58f;
                        Band(x - .09f, x + .15f, low, 1.32f, 6, twilight);
                        Band(x - .06f, x + .06f, low - .04f, low, 6, Brass);
                    }
                    return;
                }
                Triangle(At(-3.32f, 1.42f, 5), At(.18f, 1.42f, 5), At(-3.32f, 2.22f, 5), new Color32(7, 43, 36, 0));
                Triangle(At(.3f, 1.42f, 5), At(3.32f, 1.42f, 5), At(3.32f, 2.08f, 5), Ink);
                for (var n = 0; n < 5; n++)
                {
                    var spread = 1f - n * .14f;
                    Band(sun - spread, sun + spread, 1.29f - n * .17f, 1.34f - n * .17f, 6, accent);
                }
                Triangle(At(1.08f, 1.24f, 7), At(2.06f, 1.24f, 7), At(2.06f, 3.1f, 7), Ivory);
                Triangle(At(2.13f, 1.24f, 7), At(2.77f, 1.24f, 7), At(2.13f, 2.66f, 7), Ivory);
                Quad(At(1.29f, .86f, 7), At(2.54f, .86f, 7), At(2.87f, 1.14f, 7), At(1f, 1.14f, 7), Coral);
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
