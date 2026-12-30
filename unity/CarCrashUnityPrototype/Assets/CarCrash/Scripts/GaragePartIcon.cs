using UnityEngine;
using UnityEngine.UI;

namespace CarCrash
{
    [RequireComponent(typeof(CanvasRenderer))]
    internal sealed class GaragePartIcon : MaskableGraphic
    {
        private GarageUpgrade _upgrade;
        private int _option = -1;
        private bool _utility;
        private Color _paint;
        private (int style, int finish, int tire) _wheel;

        internal void SetPart(GarageUpgrade upgrade, int option, VehicleGarage garage, Color paint)
        {
            var utility = GarageCustomization.IsUtility(garage.Current.id);
            // Each wheel tile previews one substitution in the current combination.
            int Preview(GarageUpgrade part) => upgrade == part ? option : garage.GetUpgrade(part);
            var wheel = (Preview(GarageUpgrade.Wheels), Preview(GarageUpgrade.RimFinish), Preview(GarageUpgrade.Sidewalls));
            if (_upgrade == upgrade && _option == option && _utility == utility && _paint == paint && _wheel == wheel) return;
            _wheel = wheel;
            (_upgrade, _option, _utility, _paint) = (upgrade, option, utility, paint);
            raycastTarget = false;
            SetVerticesDirty();
        }

        protected override void OnPopulateMesh(VertexHelper mesh)
        {
            mesh.Clear();
            if (_option < 0) return;
            var art = new Drawing(mesh, GetPixelAdjustedRect());
            switch (_upgrade)
            {
                case GarageUpgrade.Wheels:
                case GarageUpgrade.RimFinish:
                case GarageUpgrade.Sidewalls:
                    art.Wheel(_wheel.style, _wheel.finish, _wheel.tire);
                    break;
                case GarageUpgrade.Headlights: art.Headlight(_option); break;
                case GarageUpgrade.AuxiliaryLights: art.Bumper(_option, 0); break;
                case GarageUpgrade.WindowTint: art.Window(_option); break;
                case GarageUpgrade.PaintFinish: art.Finish(_option, _paint); break;
                case GarageUpgrade.BodyKit:
                    if (_utility) art.Bumper(0, _option);
                    else art.Coupe(_option, _paint);
                    break;
                case GarageUpgrade.Livery: art.Hood(_option, _paint); break;
            }
        }

        // All geometry shares the button's canvas batch. Work in a centered
        // 64 x 46 frame so small tiles retain circular wheels and consistent trim.
        private readonly struct Drawing
        {
            private static readonly Color Black = new Color32(6, 12, 21, 255);
            private static readonly Color Steel = new Color32(96, 126, 154, 255);
            private static readonly Color Silver = new Color32(203, 222, 238, 255);
            private static readonly Color Mint = new Color32(130, 239, 220, 255);
            private static readonly Color Red = new Color32(255, 113, 72, 255);
            private static readonly Color Ivory = CoastalHudTheme.Cream;
            private readonly VertexHelper _mesh;
            private readonly Vector2 _center;
            private readonly float _scale;

            internal Drawing(VertexHelper mesh, Rect rect)
            {
                _mesh = mesh;
                _center = rect.center;
                _scale = Mathf.Min(rect.height / 46f, rect.width / 64f);
            }

            private void Vertex(Vector2 p, Color c) => _mesh.AddVert(_center + p * _scale, c, Vector2.zero);

            private void Quad(Vector2 a, Vector2 b, Vector2 c, Vector2 d, Color low, Color high)
            {
                int start = _mesh.currentVertCount;
                Vertex(a, low); Vertex(b, low); Vertex(c, high); Vertex(d, high);
                _mesh.AddTriangle(start, start+1, start+2);
                _mesh.AddTriangle(start, start+2, start+3);
            }

            private void Bar(float x, float y, float w, float h, Color tint, float slant = 0) =>
                Quad(new(x,y), new(x+w,y), new(x+w+slant,y+h), new(x+slant,y+h), tint, tint);

            private static Vector2 Polar(float a) => new(Mathf.Cos(a), Mathf.Sin(a));

            private void Disk(Vector2 center, float radius, Color low, Color high, int sides = 32)
            {
                int start = _mesh.currentVertCount;
                for (int n = 0; n < sides; n++)
                {
                    var p = Polar(n * (2 * Mathf.PI / sides));
                    Vertex(center + radius * p, Color.Lerp(low, high, p.y * .5f + .5f));
                    if (n > 1) _mesh.AddTriangle(start, start+n-1, start+n);
                }
            }

            internal void Wheel(int style, int finish, int tire)
            {
                var hub = Vector2.zero;
                var metal = GarageCustomization.RimColors[finish];
                var glint = Color.Lerp(metal, Color.white, finish switch { 0 => .26f, 1 => .35f, 2 => .95f, _ => .63f });
                if (finish == 0) metal = Color.Lerp(metal, Steel, .65f);
                Disk(hub, 22, Steel, Silver);
                Disk(hub, 21, Black, Color.Lerp(Black, Steel, .44f));
                if (tire > 0)
                {
                    var band = tire == 1 ? Ivory : Red;
                    Disk(hub, 18.8f, band, band);
                    Disk(hub, tire == 1 ? 16.2f : 17.3f, Black, Black);
                }
                Disk(hub, 15.8f, metal, glint);
                Disk(hub, style == 3 ? 12.7f : 14, Color.Lerp(Black, Steel, .3f), Black);
                int count = style switch { 1 => 10, 2 => 13, 3 => 6, 4 => 24, _ => 5 };
                for (int i = 0; i < count; i++)
                {
                    float angle = Mathf.PI*.5f + 2*Mathf.PI*i/count;
                    float twist = 0, inner = .42f, outer = .135f;
                    if (style == 1 || style == 4)
                    {
                        angle = Mathf.PI*.5f + 2*Mathf.PI*(i/2)/(count/2);
                        twist = (i%2 == 0 ? 1 : -1) * (style == 4 ? .65f : .23f);
                        inner = style == 4 ? .10f : .14f;
                        outer = style == 4 ? .042f : .075f;
                    }
                    if (style == 2) { twist = .27f; inner = .18f; outer = .10f; }
                    if (style == 3) outer = .22f;
                    Quad(Polar(angle-inner)*3, Polar(angle+inner)*3, Polar(angle+twist+outer)*15,
                        Polar(angle+twist-outer)*15, metal, glint);
                }
                if (style == 3)
                    for (int i = 0; i < 16; i++) Disk(14.3f*Polar(i*Mathf.PI/8), .88f, Black, Black, 6);
                Disk(hub, 4.8f, metal, glint, 16);
                Disk(hub, 2.6f, Black, Steel, 12);
                Disk(hub, 1.15f, Mint, Silver, 8);
            }

            internal void Headlight(int style)
            {
                var light = GarageCustomization.Lamps[style].Color;
                var shade = style switch { 1 => CoastalHudTheme.Amber, 2 => new Color(.32f,.8f,1f), _ => Silver };
                int rays = style == 3 ? 5 : 3;
                for (int i = -rays/2; i <= rays/2; i++)
                {
                    float x = style == 3 ? -30 : -26 + Mathf.Abs(i)*4;
                    float y = i * (rays == 5 ? 6 : 8);
                    Quad(new(x,y-2), new(x,y+1), new(0,y*.65f+1), new(0,y*.65f-2), shade, light);
                }
                Quad(new(-4,-13), new(18,-11), new(30,12), new(-4,12), Steel, Silver);
                Disk(new(6,0), 14, Steel, Silver);
                Disk(new(6,0), 12, Black, Steel);
                Disk(new(6,0), 9, shade, light);
                Disk(new(5,2), 5.5f, light, Color.white);
                if (style == 2) for (int i = 0; i < 3; i++) Bar(18+i*2,i*4-4,3,3,Color.white);
            }

            internal void Bumper(int lamps, int kit)
            {
                Quad(new(-25,-11), new(25,-11), new(30,10), new(-30,10), Steel, Silver);
                Quad(new(-22,-8), new(22,-8), new(26,7), new(-26,7), Black, Black);
                for (int y = -5; y <= 4; y += 4) Bar(-21,y,42,1.4f,Steel);
                if (lamps == 1) for (int side = -1; side <= 1; side += 2)
                {
                    Disk(new(side*16,0), 8, Black, Steel, 16);
                    Disk(new(side*16,0), 5.8f, Mint, Color.white, 16);
                }
                if (lamps == 2) for (int i = -4; i <= 4; i++) Bar(5*i-2,-3,4,7,Ivory);
                if (kit == 1)
                {
                    Bar(-16,-14,5,28,Mint); Bar(11,-14,5,28,Mint); Bar(-28,-2,56,5,Mint);
                }
                if (kit == 2)
                {
                    Bar(-19,-12,38,9,Steel);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        Disk(new(side*12,-11), 6, Red, Red, 12);
                        Disk(new(side*12,-11), 3, Black, Black, 12);
                    }
                }
            }

            internal void Window(int style)
            {
                var tint = style == 0 ? Steel : GarageCustomization.WindowColors[style];
                tint.a = 1;
                Quad(new(-29,-13), new(29,-13), new(20,14), new(-11,14), Steel, Silver);
                Quad(new(-24,-10), new(25,-10), new(18,11), new(-10,11), Color.Lerp(tint, Black, .55f), tint);
                Bar(-13,-10,6,21,new Color(1,1,1,.24f),12);
                Bar(-4,-10,2,21,new Color(1,1,1,.36f),12);
                Bar(7,-10,3,21,Black,1);
            }

            internal void Finish(int style, Color paint)
            {
                Disk(Vector2.zero, 20, Steel, Silver);
                Disk(Vector2.zero, 19, Color.Lerp(paint,Black,.5f), Color.Lerp(paint,Silver,.48f));
                var highlight = Color.Lerp(paint, Color.white, GarageCustomization.BodyGloss[style]);
                Disk(new(-5,7), 8+style, new Color(1,1,1,0), highlight, 20);
                if (style == 0) Bar(-10,7,9,3,Color.white,2);
            }

            internal void Coupe(int kit, Color paint)
            {
                var bright = Color.Lerp(paint, Silver, .64f);
                Quad(new(-23,1), new(17,1), new(7,11), new(-8,11), Steel, Silver);
                Quad(new(-18,2), new(12,2), new(6,9), new(-7,9), Black, Steel);
                Quad(new(-30,-9), new(29,-9), new(28,3), new(-29,1), Color.Lerp(paint,Steel,.38f), bright);
                Bar(-29,-3,8,3,Ivory,2); Bar(23,-2,6,3,Red);
                if (kit == 1) Bar(-32,-12,24,4,Mint,2);
                if (kit == 2) { Bar(22,3,4,6,Mint,2); Bar(17,8,15,4,Mint); }
                for (int side = -1; side <= 1; side += 2)
                {
                    Disk(new(side*17,-9),7,Black,Black,16);
                    Disk(new(side*17,-9),4,Steel,Silver,12);
                }
            }

            internal void Hood(int style, Color paint)
            {
                Quad(new(-27,-16), new(27,-16), new(20,16), new(-20,16),
                    Color.Lerp(paint, Steel,.26f), Color.Lerp(paint, Silver,.6f));
                Bar(-24,-13,8,3,Ivory,1); Bar(16,-13,8,3,Ivory,-1);
                if (style == 0) return;
                if (style == 1) { Bar(-7,-16,5,32,Ivory); Bar(2,-16,5,32,Ivory); return; }
                float x = style == 2 ? 0 : 9;
                var edge = style == 2 ? Red : Ivory;
                Bar(x-4,-16,8,32,style == 2 ? Black : style == 3 ? Red : Mint);
                Bar(x-7,-16,1.5f,32,edge); Bar(x+5.5f,-16,1.5f,32,edge);
            }
        }
    }
}
