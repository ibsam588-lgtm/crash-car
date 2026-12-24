using UnityEngine;

namespace CarCrash
{
    internal sealed partial class VehicleDetailKit
    {
        private VehicleImpactEffects _exhaust;

        // All coordinates are in chassis metres, measured at the actual lens
        // surfaces. A combined lamp bound can include the cab roof and indicators.
        private bool FitRear(GarageVehicle spec, Material trim, Material clear, Material alloy)
        {
            if (spec.id == "hauler") return false;
            var surround = new AtlasMesh();
            var signature = new AtlasMesh();
            var reverse = new AtlasMesh();
            var glow = new Color(.88f, .025f, .007f);
            var red = Paint("Rear LED light guide", new Color(.55f, .028f, .018f), .19f, .74f, glow);
            var plate = Paint("Deep teal plate enamel", new Color(.018f, .086f, .094f), .14f, .46f);

            void Registration(string text, float y, float z, float width = .46f)
            {
                surround.Box(0, y, z, width + .027f, .123f, .03f, .009f, trim);
                surround.Box(0, y, z - .016f, width, .108f, .009f, .004f, alloy);
                surround.Box(0, y, z - .021f, width - .012f, .096f, .005f, .003f, plate);
                Letter(text, new Vector3(0, y, z - .025f), .084f, new Color(1f, .92f, .72f), width - .075f);
            }

            void Reverse(float x, float y, float z, float width)
            {
                LensGlow(x, y, z - .038f, width + .27f, .26f, true);
                surround.Box(x, y, z + .017f, width + .021f, .056f, .046f, .008f, trim);
                reverse.Box(x, y, z - .006f, width, .036f, .012f, .005f, clear);
            }

            switch (spec.id)
            {
                case "roadbreaker":
                case "police":
                    Registration(spec.id == "police" ? "PD 016" : "EL 30 GT", .628f, -2.062f);
                    _exhaust?.AddOutlet(-.535f, .204f, -2.197f);
                    _exhaust?.AddOutlet(-.449f, .204f, -2.197f);
                    // The centre stop light only illuminates when the brake is pressed.
                    surround.Box(0, 1.042f, -2.147f, .31f, .021f, .016f, .004f, trim);
                    LensGlow(0, 1.042f, -2.162f, .55f, .17f, stopOnly: true);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        LensGlow(side * .517f, .697f, -2.119f, .84f, .36f);
                        // Follow the curve of the coupe's original tinted lenses.
                        Vector3 Lens(float x, float y) => new(side * x, y, -2.102f + .067f * x * x);
                        for (var i = 0; i < 5; i++)
                        {
                            var x = .317f + i * .079f;
                            signature.Panel(Lens(x, .688f), Lens(x + .077f, .688f),
                                Lens(x + .077f, .707f), Lens(x, .707f), Vector3.back, red);
                        }
                        Reverse(side * .373f, .626f, -2.092f, .099f);
                    }
                    break;
                case "apex":
                    Registration("APEX 05", .697f, -1.84f, .58f);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Reverse(side * .356f, .695f, -1.851f, .063f);
                        LensGlow(side * .503f, .697f, -1.849f, .39f, .39f);
                        // The roadster's outboard red lenses are circular and angled.
                        Vector3 Ring(float angle, float radius)
                        {
                            var x = Mathf.Cos(angle) * radius;
                            return new Vector3(side * (.503f + x), .697f + Mathf.Sin(angle) * radius, -1.814f + x * .23f);
                        }
                        for (int i = 0; i < 24; i++)
                        {
                            float a = i * Mathf.PI / 12, b = (i + 1) * Mathf.PI / 12;
                            signature.Panel(Ring(a, .044f), Ring(b, .044f), Ring(b, .031f), Ring(a, .031f), Vector3.back, red);
                        }
                    }
                    break;
                case "pickup":
                case "monster":
                    var lift = spec.id == "monster" ? 1.2f : 0f;
                    Registration(lift > 0 ? "EL 4X4" : "EL 155", lift + .807f, -2.716f, .437f);
                    surround.Box(0, lift + 1.033f, -2.806f, 1.45f, .096f, .024f, .009f, trim);
                    Letter(lift > 0 ? "I R O N C L A W" : "R I D G E B A C K",
                        new Vector3(0, lift + 1.033f, -2.819f), .066f, new Color(.81f, .87f, .86f), .63f);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Reverse(side * .891f, lift + .934f, -2.816f, .095f);
                        LensGlow(side * .856f, lift + 1.071f, -2.84f, .38f, .55f);
                        LensGlow(side * .887f, lift + .838f, -2.84f, .38f, .31f);
                        signature.Box(side * .843f, lift + 1.067f, -2.811f, .026f, .185f, .022f, .006f, red);
                        signature.Box(side * .889f, lift + 1.148f, -2.811f, .098f, .025f, .022f, .005f, red);
                        for (int i = 0; i < 3; i++)
                            signature.Box(side * .887f, lift + .807f + i * .031f, -2.811f, .111f, .018f, .022f, .005f, red);
                    }
                    break;
                case "suv":
                    Registration("AWD 07", .689f, -2.26f, .433f);
                    surround.Box(0, .918f, -2.338f, 1.07f, .035f, .022f, .005f, alloy);
                    foreach (float side in new[] { -1f, 1f })
                    {
                        Reverse(side * .566f, .842f, -2.343f, .089f);
                        LensGlow(side * .589f, .917f, -2.372f, .55f, .31f);
                        signature.Box(side * .589f, .917f, -2.341f, .198f, .023f, .017f, .005f, red);
                    }
                    break;
                default:
                    // Half length and deck height match the premium meshes' rear
                    // stations in create_premium_garage.py, excluding spoilers.
                    var (z, deck, plateText) = spec.id switch
                    {
                        "velocity" => (-2.29f, .68f, "RS 264"),
                        "solstice" => (-2.40f, .64f, "GT 244"),
                        "switchback" => (-2.06f, .76f, "R 223"),
                        "undertow" => (-2.48f, .67f, "EV 232"),
                        "monarch" => (-2.495f, .75f, "EL 239"),
                        "bulwark" => (-2.72f, 1.04f, "XR 166"),
                        _ => (0f, 0f, null)
                    };
                    if (plateText == null) return false;
                    Registration(plateText, deck - .164f, z - .015f);
                    signature.Box(0, deck - .058f, z - .012f, .321f, .022f, .033f, .005f, red);
                    foreach (float side in new[] { -1f, 1f })
                        Reverse(side * .444f, deck - .163f, z - .027f, .143f);
                    FitPremiumValance(surround, spec.id, z, deck, trim, alloy);
                    break;
            }

            // Reuse the truck's indexed assembly builder. Each optical function
            // has its own draw so it never writes to the body paint or livery.
            BuildAtlasMesh("Rear trim and fittings", surround);
            _reverse.Add(BuildAtlasMesh("Reverse lamp lens", reverse));
            _brakes.Add((BuildAtlasMesh("LED brake signature", signature), 0, glow));
            return true;
        }

        private void FitPremiumValance(AtlasMesh mesh, string id, float z, float deck, Material trim, Material alloy)
        {
            var bumper = deck - .32f;
            var rally = id == "switchback";
            var truck = id == "bulwark";
            var electric = id == "undertow";
            // Seat the original premium light blades in graphite recesses.
            var (x, y, width, height) = id switch
            {
                "velocity" => (.565f, -.013f, .403f, .132f),
                "solstice" => (.6f, -.044f, .396f, .116f),
                "switchback" => (.69f, -.009f, .139f, .271f),
                "monarch" => (.65f, -.045f, .399f, .134f),
                "bulwark" => (.669f, -.113f, .133f, .33f),
                _ => (.39f, -.002f, .795f, .101f)
            };
            foreach (float side in new[] { -1f, 1f })
            {
                mesh.Box(side * x, deck + y, z + .043f, width, height, .128f, .017f, trim);
                LensGlow(side * x, deck + y, z - .058f, width * 1.5f + .2f, height * 1.35f + .19f);
                if (electric)
                {
                    mesh.Box(side * .542f, bumper, z - .052f, .346f, .016f, .018f, .004f, alloy);
                    continue;
                }
                var tip = id switch { "velocity" => .532f, "switchback" => .065f, _ => .561f };
                var oval = id is "monarch" or "solstice";
                ExhaustTip(mesh, side * tip, bumper, z - .084f, oval ? .081f : .047f, trim, alloy);
                if (id == "velocity") ExhaustTip(mesh, side * .651f, bumper, z - .084f, .047f, trim, alloy);
            }
            if (truck)
            {
                mesh.Box(0f, bumper - .061f, z - .039f, 1.55f, .035f, .093f, .011f, alloy);
                return;
            }
            for (var fin = -2; fin <= 2; fin++)
            {
                if (rally && fin == 0) continue;
                mesh.Box(fin * .168f, bumper - .065f, z - .003f, .023f, .118f, .139f, .008f, trim);
            }
        }

        private void ExhaustTip(AtlasMesh mesh, float x, float y, float z, float radius, Material inner, Material rim)
        {
            _exhaust?.AddOutlet(x, y, z - .012f);
            // Rolled metal rim, dark inner sleeve and a recessed cap before
            // the bumper face. The outside sleeve extends into the diffuser.
            Vector3 Point(float angle, float scale, float depth) =>
                new(x + Mathf.Cos(angle) * radius * scale, y + Mathf.Sin(angle) * .043f * scale, z + depth);
            for (var i = 0; i < 16; i++)
            {
                float a = i * Mathf.PI / 8, b = (i + 1) * Mathf.PI / 8;
                var radial = new Vector3(Mathf.Cos(a), Mathf.Sin(a), 0f);
                mesh.Panel(Point(a, 1, .068f), Point(b, 1, .068f), Point(b, 1, 0), Point(a, 1, 0), radial, rim);
                mesh.Panel(Point(a, 1, 0), Point(b, 1, 0), Point(b, .82f, 0), Point(a, .82f, 0), Vector3.back, rim);
                mesh.Panel(Point(a, .82f, 0), Point(b, .82f, 0), Point(b, .82f, .025f), Point(a, .82f, .025f), -radial, inner);
            }
            mesh.Box(x, y, z + .03f, radius * 1.78f, .076f, .008f, .003f, inner);
        }
    }
}
