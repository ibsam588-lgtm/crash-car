using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    // The original launches occupy the north side of each baked pier. Moor the
    // larger boats stern-to along the south side, entirely outside the road.
    public sealed class MarinaFleet : MonoBehaviour
    {
        private readonly Mesh[] _berths = new Mesh[4];
        private Material _finish;

        public static void Build(Transform root)
        {
            if (root == null || root.GetComponent<MarinaFleet>() != null) return;
            var shader = Resources.Load<Shader>("ShopfrontFinish");
            if (shader == null || !shader.isSupported) return;
            var fleet = root.gameObject.AddComponent<MarinaFleet>();
            CoastalGulls.Build(root);
            fleet._finish = new Material(shader) { name = "Marina enamel, canvas and lights" };
            var boats = new BoatBuilder(root.worldToLocalMatrix);
            for (var i = 0; i < 3; i++)
            {
                // Matches RealisticCityBuilder.ExplorationPlaces. Pier half-depth
                // is 2 m. Leave room for swim platforms at the stern.
                float pier = i == 0 ? 530f : i == 1 ? 565f : 598f;
                var stern = pier - 3.6f;
                boats.Build(315.9f, stern, 180, i == 0 ? 1.22f : .96f, i, i == 1, true);
                boats.Build(326.7f, stern, 180, i == 2 ? .86f : .97f, i + 1, i != 1, true);
                boats.Build(339f, stern, 180, i == 1 ? 1.08f : .77f, i + 2, i == 2, true);
                boats.Build(352f, stern, 180, .91f, i + 3, i != 2, true);
                if (i == 0) boats.Build(367f, 540f, 122, 1.14f, 1, true, false);
                if (i == 2) boats.Build(385f, 584f, -31, 1.05f, 2, true, false);

                // One opaque pass per pier. CityVisibility manages these like
                // the district batches. There are no per-boat updates or bodies.
                Batch(i, "Sunset Marina berth " + (i + 1));
            }

            // A sailing class just beyond the surf. Keep the distant hulls outside
            // the accessible sand and cull the entire group as a single unit.
            boats.Build(387, -225, -29, .81f, 0, true, false);
            boats.Build(407, -295, 18, 1.07f, 1, true, false);
            boats.Build(452, -265, -10, .89f, 2, true, false);
            boats.Build(460, -204, -38, .78f, 3, true, false);
            Batch(3, "Vista sailing school");

            void Batch(int i, string title)
            {
                var mesh = fleet._berths[i] = boats.Finish(title);
                var batch = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
                batch.transform.SetParent(root, false);
                batch.GetComponent<MeshFilter>().sharedMesh = mesh;
                batch.GetComponent<MeshRenderer>().sharedMaterial = fleet._finish;
            }
        }

        private void OnDestroy()
        {
            foreach (var mesh in _berths) if (mesh != null) Destroy(mesh);
            if (_finish != null) Destroy(_finish);
        }

        private sealed class BoatBuilder
        {
            // Linear vertex color with lamp emission in alpha.
            private static readonly Color32 Porcelain = new(210, 216, 205, 0);
            private static readonly Color32 Shadow = new(92, 113, 120, 0);
            private static readonly Color32 Steel = new(157, 170, 175, 0);
            private static readonly Color32 Teak = new(115, 64, 29, 0);
            private static readonly Color32 Glass = new(3, 12, 21, 0);
            private static readonly Color32 Reflection = new(15, 46, 64, 0);
            private static readonly Color32 Navy = new(2, 7, 13, 0);
            private static readonly Color32 Rope = new(36, 41, 41, 0);
            private static readonly Color32 Chart = new(255, 163, 62, 180);
            private static readonly Color32[] Livery = {
                new(3, 45, 56, 0), new(177, 23, 9, 0), new(5, 30, 85, 0), new(212, 93, 10, 0)
            };
            // Transom to bow. The final stations sweep upward and narrow into the stem.
            private static readonly (float z, float beam, float deck)[] Hull = {
                (0, 2.12f, 1.46f), (2.2f, 2.42f, 1.45f), (6.6f, 2.52f, 1.50f),
                (9.7f, 2.33f, 1.59f), (12.1f, 1.97f, 1.73f), (14, 1.42f, 1.88f),
                (15.6f, .72f, 2.04f), (16.8f, .035f, 2.18f)
            };

            private readonly List<Vector3> _points = new(16000);
            private readonly List<Color32> _colors = new(16000);
            private readonly List<int> _indices = new(24000);
            private readonly Matrix4x4 _local;
            private Matrix4x4 _pose;
            private Color32 _stripe;
            public BoatBuilder(Matrix4x4 local) => _local = local;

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

            public void Build(float x, float z, float yaw, float scale, int color, bool sailing, bool moored)
            {
                var proportions = sailing ? new Vector3(.80f, .85f, 1) : Vector3.one;
                _pose = _local * Matrix4x4.TRS(new Vector3(x, -.045f, z), Quaternion.Euler(0, yaw, 0), proportions * scale);
                _stripe = Livery[color % Livery.Length];
                HullAndDeck(sailing);
                if (sailing) Sloop(moored);
                else MotorYacht((color & 1) == 0);

                for (int s = -1; s <= 1; s += 2)
                {
                    var side = Vector3.right * s;
                    var last = new Vector3(2.07f * s, 2.18f, .13f);
                    for (int i = 1; i < Hull.Length; i++)
                    {
                        var station = Hull[i];
                        var foot = new Vector3(station.beam * .986f * s, station.deck, station.z);
                        var top = foot + Vector3.up * .72f;
                        Bar(foot, top, .032f, Steel);
                        Bar(last, top, .036f, Steel);
                        if (i >= 4) Bar(last - Vector3.up * .35f, top - Vector3.up * .35f, .016f, Steel);
                        last = top;
                    }
                    if (!moored) continue;
                    // The quay edge is at z + 1.6 in world space for every stern.
                    var cleat = new Vector3(3.2f * s, .36f / (scale * proportions.y), -2.08f / scale);
                    var attachment = new Vector3(2.02f * s, 1.53f, .25f);
                    var sag = Vector3.Lerp(attachment, cleat, .52f) - Vector3.up * .32f;
                    Bar(attachment, sag, .04f, Rope);
                    Bar(sag, cleat, .04f, Rope);
                    Box(cleat + Vector3.up * .13f, new Vector3(.31f, .3f, .31f), Navy);
                    Box(cleat + Vector3.up * .31f, new Vector3(.44f, .08f, .44f), Steel);
                    for (int i = 0; i < 3; i++)
                    {
                        var fender = side * 2.59f + Vector3.forward * (3f + i * 2.4f);
                        Bar(fender + Vector3.up * .6f, fender + Vector3.up * 1.39f, .137f, Porcelain);
                        Bar(fender + Vector3.up * 1.39f, fender + Vector3.up * 1.54f, .13f, Navy);
                        Bar(fender + Vector3.up * 1.54f, fender + Vector3.up * 2.20f - side * .16f, .018f, Rope);
                    }
                }
            }

            private void HullAndDeck(bool sailing)
            {
                // Continuous chine, painted boot stripe, inset glazing and sheer line.
                for (int i = 1; i < Hull.Length; ++i)
                {
                    var a = Hull[i - 1];
                    var b = Hull[i];
                    for (int s = -1; s <= 1; s += 2)
                    {
                        Vector3 Side((float z, float beam, float deck) p, float fraction, float flare)
                        {
                            var rake = Mathf.Max(0, p.z - 11) * .19f * (1 - fraction);
                            return new Vector3(p.beam * flare * s, fraction * p.deck, p.z - rake);
                        }
                        void Band(float low, float high, float w0, float w1, Color32 color)
                        {
                            Face(Side(a, low, w0), Side(a, high, w1), Side(b, high, w1), Side(b, low, w0),
                                Vector3.right * s, color);
                        }
                        Band(-.21f, .09f, .60f, .86f, Navy);
                        Band(.09f, .18f, .86f, .91f, _stripe);
                        Band(.18f, .52f, .91f, .97f, Porcelain);
                        Band(.52f, .76f, .97f, .99f, !sailing && i is 2 or 3 or 4 ? Glass : Porcelain);
                        Band(.76f, .92f, .99f, 1, Porcelain);
                        Band(.92f, .96f, 1, 1.01f, Navy);
                        Band(.96f, 1, 1.01f, 1, Porcelain);
                        Face(Side(a, 1, 0), Side(b, 1, 0), Side(b, 1, 1), Side(a, 1, 1), Vector3.up, Teak);
                    }
                }
                Box(new Vector3(0, .63f, .09f), new Vector3(4.02f, 1.62f, .2f), Porcelain);
                Box(new Vector3(0, .35f, -.4f), new Vector3(3.93f, .18f, .94f), Teak);
                for (int s = -1; s <= 1; s += 2)
                {
                    Box(new Vector3(s * 1.71f, 1.77f, 2.02f), new Vector3(.73f, .62f, 2.7f), Porcelain);
                    Box(new Vector3(s * 1.71f, 2.11f, 2.02f), new Vector3(.76f, .12f, 2.73f), _stripe);
                }
                Box(new Vector3(0, 1.90f, 13.0f), new Vector3(1.51f, .14f, 1.53f), Steel);
                Box(new Vector3(0, 1.98f, 13.0f), new Vector3(1.38f, .08f, 1.4f), Glass);
            }

            private void MotorYacht(bool flybridge)
            {
                // Raked windscreens and long swept side windows, with a recessed
                // dark band under each hardtop and a projecting aft sunshade.
                Cabin(3.45f, 12.1f, 1.46f, 2.20f, 3.69f, 2.02f, 1.39f);
                Box(new Vector3(0, 3.75f, 6.26f), new Vector3(3.92f, .21f, 7.78f), Porcelain);
                Box(new Vector3(0, 3.60f, 3.08f), new Vector3(3.74f, .08f, 1.3f), Shadow);
                var height = 3.84f;
                if (flybridge)
                {
                    Cabin(4.57f, 9.75f, 3.83f, 4.08f, 4.99f, 1.57f, 1.05f);
                    Box(new Vector3(0, 5.06f, 6.19f), new Vector3(3.01f, .17f, 3.65f), Porcelain);
                    height = 5.12f;
                }
                for (int s = -1; s <= 1; s += 2)
                {
                    Bar(new Vector3(1.79f*s, 1.47f, 2.75f), new Vector3(1.79f*s, 3.65f, 3.15f), .06f, Steel);
                    Bar(new Vector3(1.28f*s, height, 6.41f), new Vector3(.86f*s, height+1.07f, 5.76f), .13f, Porcelain);
                    Bar(new Vector3(.86f*s, height+1.07f, 5.76f), new Vector3(.9f*s, height+2.46f, 5.55f), .025f, Steel);
                    Box(new Vector3(1.93f*s, 3.75f, 8.45f), new Vector3(.09f,.13f,.25f),
                        s < 0 ? new Color32(240, 12, 4, 215) : new Color32(5, 195, 83, 215));
                }
                Box(new Vector3(0, height+1.07f, 5.76f), new Vector3(1.95f, .16f, .44f), Porcelain);
                Box(new Vector3(0, height+1.28f, 5.76f), new Vector3(.8f, .28f, .48f), Shadow);
                var peak = new Vector3(0, height + 2.29f, 5.76f);
                Bar(peak - Vector3.up, peak, .048f, Steel);
                Pennant(peak);
            }

            private void Cabin(float aft, float bow, float baseY, float sill, float topY, float beam, float roof)
            {
                var bottom = new Vector3(beam, baseY, bow);
                var low = new Vector3(beam * .94f, sill, bow - .50f);
                var high = new Vector3(roof, topY, bow - 2.24f);
                Vector3 Edge(Vector3 p, int side, bool front) => new(p.x * side, p.y, front ? p.z : aft + (p.y - baseY) * .21f);
                for (int s = -1; s <= 1; s += 2)
                {
                    var normal = Vector3.right * s;
                    void Wall(Vector3 a, Vector3 b, Color32 color) =>
                        Face(Edge(a,s,false), Edge(a,s,true), Edge(b,s,true), Edge(b,s,false), normal, color);
                    Wall(bottom, low, Porcelain);
                    Wall(low, Vector3.Lerp(low, high, .70f), Glass);
                    Wall(Vector3.Lerp(low, high, .70f), Vector3.Lerp(low, high, .91f), Reflection);
                    Wall(Vector3.Lerp(low, high, .91f), high, Navy);
                    for (int j = 0; j <= 4; j++)
                    {
                        var a = Vector3.Lerp(Edge(low,s,false), Edge(low,s,true), j * .25f);
                        var b = Vector3.Lerp(Edge(high,s,false), Edge(high,s,true), j * .25f);
                        Bar(a, b, j == 0 || j == 4 ? .104f : .052f, j == 0 ? Porcelain : Navy);
                    }
                    var front = s > 0;
                    Face(Edge(bottom,-1,front), Edge(bottom,1,front), Edge(low,1,front), Edge(low,-1,front),
                        Vector3.forward * s, Porcelain);
                    Face(Edge(low,-1,front), Edge(low,1,front), Edge(high,1,front), Edge(high,-1,front),
                        Vector3.forward * s, front ? Glass : Reflection);
                    Bar(Vector3.Lerp(Edge(low,-1,front), Edge(low,1,front), .5f),
                        Vector3.Lerp(Edge(high,-1,front), Edge(high,1,front), .5f), .046f, Navy);
                }
            }

            private void Sloop(bool moored)
            {
                Cabin(4.1f, 11.8f, 1.47f, 1.92f, 2.49f, 1.66f, 1.13f);
                Box(new Vector3(0, 2.52f, 6.97f), new Vector3(2.48f, .14f, 5.7f), Porcelain);
                var peak = new Vector3(0, 22, 9.32f);
                var boom = new Vector3(0, 4.11f, .74f);
                var tack = new Vector3(0, 4.02f, peak.z);
                var bow = new Vector3(0, 2.23f, 16.57f);
                Bar(new Vector3(0, 2.5f, peak.z), peak, .128f, Steel);
                Bar(boom, tack, .136f, Porcelain);
                Bar(peak, bow, moored ? .077f : .04f, moored ? Porcelain : Steel);
                Bar(peak, new Vector3(0, 1.48f, 0), .032f, Rope);
                for (int s = -1; s <= 1; s += 2)
                {
                    var spreader = new Vector3(s * 2.28f, 11.40f, 9.32f);
                    Bar(new Vector3(0, 11.4f, 9.32f), spreader, .06f, Steel);
                    Bar(new Vector3(s * 2.22f, 1.57f, 8.57f), spreader, .032f, Rope);
                    Bar(spreader, peak, .034f, Rope);
                    Bar(new Vector3(s * 1.82f, 1.47f, 1.3f), new Vector3(s * 1.82f, 3.6f, 1.3f), .061f, Steel);
                }
                Box(new Vector3(0, 3.61f, 2.21f), new Vector3(3.75f, .17f, 2.54f), _stripe);
                if (moored)
                {
                    // Stow the mainsail under canvas while alongside.
                    Bar(boom + Vector3.up * .35f, tack + Vector3.up * .35f, .33f, _stripe);
                    for (var z = 1.7f; z < 9; z += 2.1f)
                        Bar(new Vector3(0, 3.94f, z), new Vector3(0, 4.81f, z), .08f, Porcelain);
                }
                else
                {
                    Sail(peak - Vector3.up * .38f, tack, boom + Vector3.left * 2.5f);
                    Sail(peak - Vector3.up * 2f, bow, new Vector3(-2.37f, 4.13f, 10.2f));
                }
                Pennant(peak);
            }

            private void Sail(Vector3 head, Vector3 tack, Vector3 clew)
            {
                // Sewn panels with a curved belly and a band of colored canvas.
                Vector3 Panel(float span, float level) => Vector3.Lerp(
                    Vector3.Lerp(tack, clew, span) + Vector3.left * Mathf.Sin(span * Mathf.PI) * 1.25f, head, level);
                for (int i = 0; i < 5; i++)
                for (int j = 0; j < 6; j++)
                {
                    float a = i / 5f, b = (i + 1) / 5f, c = j / 6f, d = (j + 1) / 6f;
                    var tint = i == 4 || j == 3 ? _stripe : Porcelain;
                    Cloth(Panel(a,c), Panel(b,c), Panel(b,d), Panel(a,d), tint);
                }
            }

            private void Pennant(Vector3 tip)
            {
                Box(tip, Vector3.one * .17f, Chart);
                var fold = tip + new Vector3(.82f, -.21f, -.31f);
                Cloth(tip, fold, fold - Vector3.up * .66f, tip - Vector3.up * .91f, _stripe);
                var tail = tip + new Vector3(2.1f, -.2f, -.30f);
                Cloth(fold, tail, tail - Vector3.up * .20f, fold - Vector3.up * .66f, Chart);
            }

            private void Cloth(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color32 tint)
            {
                Face(a, b, c, d, Vector3.zero, tint);
                Face(d, c, b, a, Vector3.zero, tint);
            }

            private void Box(Vector3 center, Vector3 size, Color32 tint)
            {
                var half = size * .5f;
                var x = Vector3.right * half.x;
                var y = Vector3.up * half.y;
                var z = Vector3.forward * half.z;
                for (int s = -1; s <= 1; s += 2)
                {
                    void Plane(Vector3 n, Vector3 u, Vector3 v)
                    {
                        var p = center + n;
                        Face(p - u - v, p + u - v, p + u + v, p - u + v, n, tint);
                    }
                    Plane(s*x, y, z);
                    Plane(s*y, x, z);
                    Plane(s*z, x, y);
                }
            }

            // Four-sided section for slim rails, cables and mast shrouds.
            private void Bar(Vector3 a, Vector3 b, float radius, Color32 tint)
            {
                var axis = (b - a).normalized;
                var u = Vector3.Cross(axis, Mathf.Abs(axis.y) > .95f ? Vector3.right : Vector3.up).normalized * radius;
                var v = Vector3.Cross(axis, u);
                Face(a + u, a + v, b + v, b + u, u + v, tint);
                Face(a + v, a - u, b - u, b + v, v - u, tint);
                Face(a - u, a - v, b - v, b - u, -u - v, tint);
                Face(a - v, a + u, b + u, b - v, u - v, tint);
            }

            private void Face(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Vector3 normal, Color32 tint)
            {
                if (Vector3.Dot(Vector3.Cross(b-a, c-a), normal) < 0f) (b, d) = (d, b);
                var n = _points.Count;
                _points.Add(_pose.MultiplyPoint3x4(a));
                _points.Add(_pose.MultiplyPoint3x4(b));
                _points.Add(_pose.MultiplyPoint3x4(c));
                _points.Add(_pose.MultiplyPoint3x4(d));
                for (int i = 0; i < 4; ++i) _colors.Add(tint);
                _indices.Add(n); _indices.Add(n+1); _indices.Add(n+2);
                _indices.Add(n); _indices.Add(n+2); _indices.Add(n+3);
            }
        }
    }
}
