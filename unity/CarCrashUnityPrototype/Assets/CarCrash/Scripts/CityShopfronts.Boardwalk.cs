using UnityEngine;

namespace CarCrash
{
    internal sealed partial class CityShopfronts
    {
        private sealed partial class Geometry
        {
            // The four solid kiosks have identical baked shells, 4 m x 4.5 m.
            // Reuse those walls and keep furniture inside the existing counter.
            private void Kiosk(int shop, float z)
            {
                var accent = shop switch
                {
                    0 => Surf,
                    1 => new Color32(201, 41, 50, 0),
                    2 => new Color32(7, 29, 55, 0),
                    _ => new Color32(213, 70, 13, 0)
                };
                var frame = shop == 2 ? Teak : Ivory;
                Block(305, .16f, z, 4.1f, .27f, 4.63f, Ink);
                Block(304.85f, 2.86f, z, 4.52f, .21f, 4.84f, accent);
                Block(303.8f, 3.13f, z, 6.54f, .1f, 5.23f, frame);
                Block(304.2f, 3.26f, z, 5.44f, .16f, 5.04f, accent);
                Block(302.97f, 1.61f, z, .1f, 1.44f, 4.12f, Ink);
                Block(302.88f, 1.64f, z, .08f, 1.22f, 3.85f, new Color32(4, 12, 16, 20));
                Block(302.65f, 2.6f, z, .12f, .59f, 4.2f, Ink);
                Block(302.86f, .97f, z, .65f, .11f, 4.22f, Teak);
                Block(302.69f, .889f, z, .21f, .05f, 4.17f, Lamp);
                Block(302.68f, 2.295f, z, .24f, .05f, 4.12f, Lamp);
                for (int slat = -8; slat <= 8; slat++)
                    Block(302.96f, .58f, z + slat * .24f, .09f, .64f, .215f, slat % 3 == 0 ? Teak : Brass);

                for (int side = -1; side <= 1; side += 2)
                {
                    Block(302.94f, 1.45f, z + side * 2.16f, .19f, 2.65f, .19f, frame);
                    Block(306.92f, 1.45f, z + side * 2.24f, .19f, 2.65f, .15f, frame);
                    Block(304.98f, 2.61f, z + side * 2.3f, 4, .16f, .13f, Teak);
                    // Hang a framed travel print on the return wall of each food stall.
                    if (shop != 0) BeachPrint(305.29f, z + side * 2.31f, side, shop, accent);
                    Rosette(new Vector3(303.43f, .03f, z + side * 2.87f), .91f, 14, true);
                }

                for (int j = 0; j < 11; j++)
                {
                    var cloth = j % 2 == 0 ? accent : Ivory;
                    var a = new Vector3(300.47f, 2.69f, z - 2.475f + j * .45f);
                    var b = a + new Vector3(1.09f, .53f, 0);
                    var wide = Vector3.forward * .45f;
                    Sheet(a, b, b + wide, a + wide, cloth);
                    var end = a - Vector3.up * .13f;
                    Sheet(a, a + wide, end + wide, end, cloth);
                    Sheet(end, end + wide, end + wide * .75f - Vector3.up * .08f,
                        end + wide * .25f - Vector3.up * .08f, cloth);
                    if (j % 2 == 1)
                        Block(300.68f, 2.52f, a.z + .22f, .093f, .12f, .093f, Lamp);
                }

                // Recessed menu board with price column, shelf and display stock.
                Block(302.79f, 1.65f, z - 1.22f, .07f, 1.07f, 1.11f, Brass);
                Block(302.74f, 1.65f, z - 1.22f, .05f, .99f, 1.03f, Ink);
                Block(302.7f, 2.02f, z - 1.22f, .032f, .088f, .74f, Lamp);
                for (int n = 0; n < 4; n++)
                {
                    float y = 1.82f - n * .17f;
                    float span = .38f + (n + shop) % 3 * .092f;
                    Block(302.7f, y, z - 1.62f + span * .5f, .04f, .037f, span, Ivory);
                    Block(302.7f, y, z - .87f, .04f, .054f, .13f, Gold);
                }

                if (shop == 0)
                {
                    // Surfboards mounted on shaded rails, not in the driving lane.
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Block(305.26f, .49f, z + side * 2.35f, 3.12f, .14f, .19f, Teak);
                        Block(305.26f, 1.94f, z + side * 2.35f, 3.12f, .14f, .19f, Teak);
                        for (int b = 0; b < 4; b++)
                            Surfboard(304.13f + b * .74f, z + side * 2.51f, side, b);
                    }
                    // Piled, folded beach towels.
                    for (int stack = 0; stack < 3; stack++)
                    for (int n = 0; n < 3 + stack; n++)
                        Block(302.69f, 1.074f + n * .088f, z - .19f + stack * .65f, .31f, .084f, .55f,
                            n % 2 == 0 ? Ivory : stack == 0 ? Surf : stack == 1 ? Coral : Gold);
                    return;
                }

                Block(302.73f, 1.67f, z + .65f, .24f, .066f, 2.24f, Brass);
                for (int tier = 0; tier < 2; tier++)
                for (int col = 0; col < 7; col++)
                {
                    float height = (shop == 1 ? .17f : .27f) + (col + tier) % 3 * .025f;
                    float y = tier == 0 ? 1.024f : 1.704f;
                    float along = z - .22f + col * .284f;
                    var tint = col % 3 == 0 ? accent : col % 3 == 1 ? Gold : Surf;
                    Block(302.69f, y + height * .5f, along, .15f, height, .16f, tint);
                    Block(302.69f, y + height, along, .12f, .10f, .11f, Ivory);
                    if (shop != 1) Block(302.69f, y + height + .08f, along, .068f, .12f, .068f, tint);
                }
            }

            private void Surfboard(float x, float z, int side, int style)
            {
                float height = 2.36f - .16f * (style % 3);
                var dye = style switch { 0 => Gold, 1 => Ivory, 2 => Surf, _ => Coral };
                var line = style == 1 ? Coral : Ivory;
                Vector3 Rim(float t, float across)
                {
                    float span = .324f * Mathf.Pow(Mathf.Max(0, Mathf.Sin(Mathf.PI * (.1f + .9f * t))), .66f);
                    return new Vector3(x + .12f * (t - .5f) + across * span, .15f + t * height, z);
                }
                for (int i = 0; i < 12; i++)
                {
                    float t = i / 12f, u = (i + 1) / 12f;
                    Sheet(Rim(t, -1), Rim(t, 1), Rim(u, 1), Rim(u, -1), i == style + 2 || i == 9 ? line : dye);
                }
                Block(x, 1.3f, z + side * .015f, .02f, 1.88f, .03f, line);
            }

            private void BeachPrint(float x, float z, int side, int shop, Color32 accent)
            {
                Block(x, 1.4f, z, 2.8f, 1.91f, .09f, Ivory);
                Block(x, 1.4f, z + side * .05f, 2.63f, 1.75f, .05f, shop == 2 ? DeepSea : accent);
                var centre = new Vector3(x, 1.48f, z + side * .09f);
                for (int k = 0; k < 20; k++)
                    Triangle(centre, centre + Radial(k,20) * .63f, centre + Radial(k + side,20) * .63f, Lamp);
                for (int i = 0; i < 4; i++)
                    Block(x, 1.48f - i * .14f, z + side * .115f, 2.65f, .079f, .03f, DeepSea);
                Block(x, .76f, z + side * .115f, 2.65f, .47f, .035f, DeepSea);
                Triangle(new(x - side, 1.03f, z + side * .144f), new(x + side * .1f, 1.03f, z + side * .144f),
                    new(x - side * .31f, 2.11f, z + side * .144f), Ivory);
            }

            // The sand lies beyond the 310 m world limit. Give the long straight a
            // recognisable landmark without introducing props in a drivable area.
            private void LifeguardStation(float x, float z)
            {
                var rescue = new Color32(208, 19, 7, 0);
                var timber = new Color32(71, 45, 21, 0);
                var glass = new Color32(9, 36, 46, 15);
                for (int side = -1; side <= 1; side += 2)
                for (int end = -1; end <= 1; end += 2)
                {
                    Block(x + 1.9f * side, 1.13f, z + 2.28f * end, .28f, 2.55f, .28f, timber);
                    Block(x + 2.28f * side, 3.01f, z + 2.75f * end, .11f, 1.08f, .11f, Ivory);
                }
                Block(x, 2.35f, z, 4.86f, .25f, 5.8f, timber);
                Block(x, 2.54f, z, 4.86f, .13f, 5.8f, Ivory);
                Block(x, 3.17f, z, 3.23f, 1.12f, 3.94f, Surf);
                Block(x, 4.32f, z, 3.17f, 1.23f, 3.85f, glass);
                for (int side = -1; side <= 1; side += 2)
                {
                    // Paired window mullions, balcony rails and timber siding.
                    for (int n = -1; n <= 1; n++)
                    {
                        Block(x + 1.59f * side, 4.3f, z + n * 1.87f, .13f, 1.24f, .13f, Ivory);
                        Block(x + n * 1.52f, 4.3f, z + side * 1.93f, .13f, 1.24f, .13f, Ivory);
                    }
                    for (int n = 0; n < 2; n++)
                    {
                        float rail = 2.91f + n * .52f;
                        Block(x + side * 2.28f, rail, z, .095f, .088f, 5.52f, Ivory);
                        Block(x, rail, z + side * 2.75f, 4.58f, .088f, .095f, Ivory);
                    }
                    Block(x + side * 1.61f, 3.76f, z, .18f, .09f, 4.02f, Ivory);
                    Block(x, 3.76f, z + side * 1.98f, 3.29f, .09f, .18f, Ivory);
                }
                Block(x, 4.97f, z, 4.26f, .18f, 5.01f, Ivory);
                Block(x, 5.12f, z, 4.39f, .19f, 5.14f, rescue);
                Block(x, 5.34f, z, 3.6f, .28f, 4.47f, rescue);
                Block(x - 2.04f, 4.87f, z, .066f, .074f, 4.95f, Lamp);
                // Access stairs and two high-visibility flags.
                for (int i = 0; i < 10; i++)
                    Block(x - 1.42f, .15f + .25f * i, z - 6.6f + .38f * i, 1.36f, .22f, .42f, timber);
                Block(x, 6.82f, z, .067f, 3.5f, .067f, Ink);
                for (int i = 0; i < 2; i++)
                {
                    var p = new Vector3(x, 8.5f - 1.05f * i, z);
                    var q = p + new Vector3(1.85f, -.28f, -.65f);
                    Sheet(p, q, q - Vector3.up * .59f, p - Vector3.up * .79f, i == 0 ? rescue : Gold);
                }
            }

            private void SunLounge(float x, float z, Color32 dye)
            {
                Block(x, 1.17f, z, .058f, 2.47f, .058f, Teak);
                var top = new Vector3(x, 2.48f, z);
                for (int i = 0; i < 12; i++)
                {
                    var shade = i % 2 == 0 ? Ivory : dye;
                    var a = Radial(i, 12);
                    var b = Radial(i+1, 12);
                    var l = new Vector3(x + 1.56f * a.x, 1.84f, z + 1.56f * a.y);
                    var r = new Vector3(x + 1.56f * b.x, 1.84f, z + 1.56f * b.y);
                    Triangle(top, l, r, shade);
                    Triangle(top, r, l, shade);
                    Sheet(l, r, r - Vector3.up * .14f, l - Vector3.up * .14f, shade);
                }
                for (int side = -1; side <= 1; side += 2)
                {
                    var leg = z + side * .83f;
                    Block(x + .69f, .14f, leg, 2.18f, .26f, .71f, Ivory);
                    Block(x + .69f, .3f, leg, 2.18f, .07f, .65f, dye);
                    var foot = new Vector3(x - .25f, .34f, leg - .36f);
                    var head = foot + new Vector3(-.51f,.64f,0);
                    var across = Vector3.forward * .72f;
                    Sheet(foot, head, head + across, foot + across, Ivory);
                }
            }

            private void BeachFacilities()
            {
                // Finish the reverse of the existing 6.8 m landmark board.
                // Keep the painted face and its text clear for arriving drivers.
                Block(286, 1.2f, -257.89f, 6.78f, .9f, .035f, Ivory);
                Block(286, 1.2f, -257.855f, 6.62f, .78f, .05f, DeepSea);
                for (int side = -1; side <= 1; side += 2)
                {
                    Block(286 + side * 2.02f, 1.23f, -257.82f, 2.23f, .056f, .04f, Ice);
                    Block(286 + side * 1.86f, 1.1f, -257.82f, 1.91f, .028f, .04f, Ivory);
                }
                Triangle(new(285.44f, 1.12f, -257.81f), new(285.97f, 1.12f, -257.81f),
                    new(285.97f, 1.54f, -257.81f), Ivory);
                Triangle(new(286.04f, 1.12f, -257.81f), new(286.46f, 1.12f, -257.81f),
                    new(286.04f, 1.47f, -257.81f), Gold);
                Quad(new(285.52f, .93f, -257.81f), new(286.44f, .93f, -257.81f),
                    new(286.59f, 1.057f, -257.81f), new(285.36f, 1.057f, -257.81f), Coral);
                LifeguardStation(325f, -273f);
                for (int row = 0; row < 8; row++)
                {
                    float z = -317f + row * 21f;
                    if (Mathf.Abs(z + 273f) < 11f) continue;
                    var cloth = row % 3 == 0 ? Coral : row % 3 == 1 ? Gold : Surf;
                    SunLounge(327 + row % 4, z, cloth);
                    SunLounge(340 + row % 3, z + 6f, row % 2 == 0 ? Surf : Coral);
                }
            }
        }
    }
}
