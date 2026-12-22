using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    public sealed partial class RacingHudGraphic
    {
        // Small vector illustrations share the HUD material and remain sharp on tablets.
        private static void DrawCoupe(VertexHelper v, Rect rect)
        {
            var s = Mathf.Min(rect.width / 160f, rect.height / 90f);
            Vector2 P(float x, float y) => rect.center + new Vector2(x - 80, y - 45) * s;
            var ink = CoastalHudTheme.Ink;
            var cream = CoastalHudTheme.Cream;
            var gold = CoastalHudTheme.Amber;
            var glass = new Color32(64, 125, 126, 255);
            Disc(v, P(96, 49), s * 36, gold);
            for (int i = 0; i < 4; i++)
                Line(v, P(53, 36 + 5 * i), P(134, 36 + 5 * i), s * (3 - i * .55f), CoastalHudTheme.Coral);
            Line(v, P(10, 41), P(54, 41), 2*s, cream);
            Line(v, P(2, 32), P(48, 32), 3*s, cream);
            Line(v, P(18, 23), P(56, 23), 2*s, cream);
            Line(v, P(26, 13), P(152, 13), 3*s, ink);
            Four(v, P(35, 19), P(153, 19), P(148, 34), P(30, 40), ink, ink);
            Four(v, P(31, 33), P(148, 29), P(131, 38), P(29, 42), cream, cream);
            Four(v, P(42, 41), P(119, 37), P(94, 56), P(71, 56), cream, cream);
            Four(v, P(55, 41), P(110, 39), P(93, 53), P(72, 53), ink, ink);
            Four(v, P(80, 42), P(103, 40), P(92, 51), P(83, 51), ink, glass);
            Line(v, P(76, 41), P(80, 53), 3*s, cream);
            Line(v, P(37, 41), P(29, 50), 3*s, ink);
            Line(v, P(22, 50), P(46, 50), 3*s, ink);
            Line(v, P(34, 35), P(43, 35), 4*s, CoastalHudTheme.Coral);
            Line(v, P(137, 31), P(148, 31), 3*s, gold);
            Line(v, P(68, 24), P(112, 28), 2*s, cream);
            for (int i = 0; i < 2; i++)
            {
                var hub = P(i == 0 ? 53 : 126, 23);
                Disc(v, hub, 13*s, ink);
                Disc(v, hub, 8*s, cream);
                Disc(v, hub, 6*s, ink);
                Disc(v, hub, 2*s, gold);
            }
        }

        private static void DrawFlag(VertexHelper v, Rect rect)
        {
            var s = Mathf.Min(rect.width, rect.height);
            Vector2 P(float x, float y) => rect.center + new Vector2(x - .5f, y - .5f) * s;
            Vector2 Flag(float u, float t) => P(.22f + .69f*u + t*.105f, .33f + .49f*t + .07f*Mathf.Sin(u*6f));
            var ink = CoastalHudTheme.Ink;
            var mint = CoastalHudTheme.Seafoam;
            for (int i = 0; i < 3; i++)
                Line(v, P(.04f + .05f*i, .34f + i*.12f), P(.35f, .34f + i*.12f), s*.025f, mint);
            Line(v, P(.16f,.07f), P(.34f,.91f), s*.05f, mint);
            Disc(v,P(.34f,.91f),s*.04f,CoastalHudTheme.Cream);
            for (int row = 0; row < 4; row++)
            for (int col = 0; col < 6; col++)
            {
                var c = (row + col) % 2 == 0 ? CoastalHudTheme.Cream : ink;
                Four(v, Flag(col/6f,row/4f), Flag((col+1)/6f,row/4f),
                    Flag((col+1)/6f,(row+1)/4f), Flag(col/6f,(row+1)/4f), c, c);
            }
        }

        private static void DrawCoast(VertexHelper v, Rect rect)
        {
            var s = Mathf.Min(rect.width, rect.height);
            Vector2 P(float x, float y) => rect.center + new Vector2(x - .5f, y - .5f) * s;
            var ink = new Color32(10, 24, 46, 255);
            var water = CoastalHudTheme.Seafoam;
            Disc(v, P(.48f,.53f), .36f*s, CoastalHudTheme.Coral);
            for (int i=0; i<4; i++)
                Line(v, P(.11f,.5f-i*.08f), P(.86f,.5f-i*.08f), s*(.017f+i*.011f), new Color32(37,44,76,255));
            Line(v, P(.03f,.21f), P(.88f,.21f), .036f*s, water);
            Line(v, P(.14f,.14f), P(.53f,.14f), .023f*s, water);
            Line(v, P(.31f,.08f), P(.45f,.08f), .02f*s, water);
            Triangle(v, P(.36f,.19f), P(.94f,.19f), P(.74f,.32f), ink);
            Four(v, P(.71f,.22f), P(.79f,.22f), P(.67f,.69f), P(.64f,.69f), ink, ink);
            var top = P(.65f,.66f);
            for(int i = 0; i < 8; i++)
            {
                var angle = (i*43+12)*Mathf.Deg2Rad;
                var dir = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                var tip = top + dir*(.325f*s) + Vector2.down*.115f*s;
                var mid = top + dir*(.19f*s);
                var n = new Vector2(-dir.y,dir.x)*(.052f*s);
                Triangle(v, top, mid+n, mid-n, ink);
                Triangle(v, mid+n, mid-n, tip, ink);
            }
        }
    }
}
