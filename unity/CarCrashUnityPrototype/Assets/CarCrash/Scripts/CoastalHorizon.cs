using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // A continuous horizon outside the road grid. Three independently culled
    // strips leave the east open to the sea. No simulation or collision geometry.
    public sealed class CoastalHorizon : MonoBehaviour
    {
        private Material _finish;
        private Material _glass;
        private readonly List<Mesh> _meshes = new(6);

        public static void Build(Transform root)
        {
            if (root == null || root.TryGetComponent<CoastalHorizon>(out _)) return;
            var shader = Resources.Load<Shader>("ShopfrontFinish");
            if (shader == null || !shader.isSupported) return;
            var horizon = root.gameObject.AddComponent<CoastalHorizon>();
            horizon._finish = new Material(shader) { name = "Headland stone and foliage" };
            var glass = Resources.Load<Shader>("DistantSkyline");
            if (glass != null && glass.isSupported)
                horizon._glass = new Material(glass) { name = "Coastal tower facades" };
            var landscape = new Landscape();
            void Strip(string name, int coast, int start, int end, int seed, Vector3 anchor, Vector3 outward)
            {
                var terrain = landscape.Create(name, coast, start, end, seed);
                horizon.Attach(terrain, anchor, outward, horizon._finish);
                if (horizon._glass != null)
                    horizon.Attach(landscape.Skyline(name), anchor, outward, horizon._glass);
            }
            Strip("Marina headland", 1, -570, 590, 3729,
                Vector3.forward * CityRoadNetwork.MaxZ, Vector3.forward);
            Strip("Vista bluffs", -1, -590, 570, 6187,
                Vector3.forward * CityRoadNetwork.MinZ, Vector3.back);
            Strip("Western foothills", 0, -640, 880, 9137,
                Vector3.right * CityRoadNetwork.MinX, Vector3.left);
        }

        private void Attach(Mesh mesh, Vector3 anchor, Vector3 outward, Material material)
        {
            _meshes.Add(mesh);
            var strip = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            strip.transform.SetParent(transform, false);
            strip.transform.SetLocalPositionAndRotation(anchor, Quaternion.LookRotation(outward));
            strip.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = strip.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
            renderer.motionVectorGenerationMode = MotionVectorGenerationMode.ForceNoMotion;
        }

        private void OnDestroy()
        {
            foreach (var mesh in _meshes) Destroy(mesh);
            if (_finish != null) Destroy(_finish);
            if (_glass != null) Destroy(_glass);
        }

        private sealed class Landscape
        {
            // Coordinates run along the edge and away from town. Sample the
            // first few slopes more densely than the distant mountain crest.
            private static readonly float[] Depths = {
                1, 4, 8, 13, 18, 23, 28, 33, 38, 43, 49, 55, 62, 69, 76, 84, 92,
                102, 113, 125, 137, 150, 164, 178, 193, 209, 225, 242, 260, 280, 305, 340
            };

            private readonly List<Vector3> _points = new(16000);
            private readonly List<Color32> _colors = new(16000);
            private readonly List<int> _triangles = new(68000);
            private System.Random _random;
            private float _phase;
            private int _coast;

            private float Range(float lo, float hi) => Mathf.Lerp(lo, hi, (float)_random.NextDouble());
            private float Noise(float x, float z, float scale) =>
                Mathf.PerlinNoise(_phase + x / scale, 23.71f + z / scale);

            private static float Peak(float delta, float width)
            {
                float t = Mathf.Clamp01(1f - Mathf.Abs(delta) / width);
                return t * t * (3f - 2f * t);
            }

            // Offset the three crests, cutting coves through the seaward ends.
            // Their separation produces real parallax, especially on the coast road.
            private float Height(float x, float z)
            {
                float coast = x * _coast;
                float broad = Noise(x, z, 109f);
                float fold = Noise(x, z, 41f);
                float grit = Noise(x, z, 13f);
                float near = Peak(z - 56f - 32f * (broad - .5f), 54f);
                float middle = Peak(z - 143f - 43f * (fold - .5f), 96f);
                float high = Peak(z - 259f - 52f * (broad - .5f), 119f);
                float valley = 1f - .73f * Peak(coast - 214f, 104f);
                float hills = near * (4f + 12f * broad + 6f * fold + 5f * Peak(coast - 366f, 60f)) * valley;
                hills += middle * (12f + 30f * broad + 11f * fold) * valley;
                hills += high * (33f + 49f * broad + 12f * fold);
                float rock = (grit - .5f) * (1.5f + .035f * hills);
                float ground = Mathf.Max(0f, hills + rock + 2.8f * fold);
                float shore = 317f + 117f * Peak(z - 62f, 52f) + 63f * Peak(z - 142f, 100f)
                    + 185f * Peak(z - 264f, 115f) + (fold - .5f) * 39f;
                float land = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(-5f, 24f, shore - coast));
                return Mathf.Lerp(-1.2f, ground, land * Mathf.Clamp01((z - 1) / 7f));
            }

            // The shared Lambert shader uses linear vertex color and alpha for
            // emission. Natural materials never glow, even under the night sky.
            private Color Surface(float x, float y, float z, float grade)
            {
                float patch = Noise(x + 13f, z, 23f);
                float grove = Noise(x, z - 40, 63f);
                var brush = Color.Lerp(new Color(.013f, .049f, .038f, 0), new Color(.107f, .156f, .052f, 0), patch);
                var grass = Color.Lerp(brush, new Color(.168f, .132f, .048f, 0), Mathf.SmoothStep(0f, 1f, (grove-.4f)*2.2f));
                var stone = Color.Lerp(new Color(.135f, .13f, .116f, 0), new Color(.44f, .365f, .262f, 0), patch);
                var color = Color.Lerp(grass, stone, Mathf.InverseLerp(.50f, 1.14f, grade + patch * .24f));
                if (_coast != 0 && x * _coast > 311 && y < 2f)
                    color = Color.Lerp(stone, color, Mathf.Clamp01(y * .5f));
                return Color.Lerp(color, new Color(.116f,.205f,.304f,0), .88f * Mathf.InverseLerp(80f, 250f, z));
            }

            internal Mesh Create(string name, int coast, int start, int end, int seed)
            {
                _points.Clear();
                _colors.Clear();
                _triangles.Clear();
                _random = new System.Random(seed);
                _phase = Range(102, 640);
                _coast = coast;
                int stride = Depths.Length;
                for (int x = start; x <= end; x += 5)
                for (int j = 0; j < stride; j++)
                {
                    float z = Depths[j];
                    float y = Height(x, z);
                    int v = _points.Count;
                    float slope = j == 0 ? 0 : Mathf.Abs(y - _points[v - 1].y) / (z - Depths[j - 1]);
                    if (x != start) slope = Mathf.Max(slope, Mathf.Abs(y - _points[v - stride].y) / 5f);
                    Vertex(new Vector3(x,y,z), Surface(x,y,z,slope));
                    if (j == 0 || x == start) continue;
                    Face(v - stride - 1, v - stride, v);
                    Face(v - stride - 1, v, v - 1);
                }

                // Wind-bent groves break up the ridge line and the empty meadow
                // beyond each road. Keep the mouth of the bay clear of foliage.
                for (float x = start + 16; x < end - 16; x += Range(9f, 21f))
                {
                    float d = Range(16f, 86f);
                    float span = Range(3f, 10f);
                    for (int i = 0; i < 9; i++)
                    {
                        float u = x + Range(-span, span);
                        float z = d + Range(-5, 5);
                        float y = Ground(u, z, start);
                        if (y < .6f || u * coast > 371f) continue;
                        Grove(new Vector3(u, y, z), Range(.95f, 2.7f), start);
                    }
                }
                var mesh = new Mesh { name = name };
                mesh.SetVertices(_points);
                mesh.SetColors(_colors);
                mesh.SetTriangles(_triangles, 0);
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                return mesh;
            }

            // Anchor each skirt to the actual terrain triangle. Sampling the noise
            // again between grid vertices leaves visible gaps on the steeper banks.
            private float Ground(float x, float z, int start)
            {
                int j = 0;
                while (Depths[j + 1] < z) j++;
                float column = (x - start) / 5f;
                int i = (int)column * Depths.Length + j;
                float u = column - (int)column;
                float v = Mathf.InverseLerp(Depths[j], Depths[j+1], z);
                return _points[i].y * (1f - Mathf.Max(u, v))
                    + _points[i + (u > v ? Depths.Length : 1)].y * Mathf.Abs(u - v)
                    + _points[i + Depths.Length + 1].y * Mathf.Min(u, v);
            }

            private void Grove(Vector3 root, float size, int start)
            {
                float height = size * Range(.5f, 1.08f);
                float tilt = size * Range(-.18f, .18f);
                var tint = Color.Lerp(new Color(.009f,.029f,.018f,0), new Color(.058f,.106f,.025f,0), Range(0, 1));
                int first = _points.Count;
                const int sides = 6;
                for (int i = 0; i < sides; i++)
                {
                    float a = i * (Mathf.PI * 2 / sides);
                    var radial = new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a)) * size * Range(.75f, 1.2f);
                    var foot = root + radial;
                    foot.y = Mathf.Min(Ground(foot.x,foot.z,start), root.y) - .42f * size;
                    Vertex(foot, tint * .32f);
                    Vertex(root + radial * .69f + new Vector3(tilt, height * Range(.43f,.85f), 0), tint * Range(.7f,1.25f));
                }
                int top = _points.Count;
                Vertex(root + new Vector3(tilt, height, 0), tint * 1.3f);
                for (int i = 0; i < sides; i++)
                {
                    int a = first + 2*i, b = first + 2*((i+1)%sides);
                    Face(a,a+1,b);
                    Face(b,a+1,b+1);
                    Face(a+1,top,b+1);
                }
            }

            // Skyline facades use one draw per edge. Windows and light patterns
            // live in facade coordinates rather than thousands of tiny objects.
            private readonly List<Vector4> _facades = new(8192);
            private float _buildingKey;

            internal Mesh Skyline(string name)
            {
                _points.Clear();
                _triangles.Clear();
                _colors.Clear();
                _facades.Clear();
                if (_coast == 0)
                {
                    Quarter(-234, 9, 59);
                    Quarter(71, 15, 112);
                    Quarter(445, 11, 73);
                }
                else
                {
                    Quarter(_coast * 207, 13, _coast == 1 ? 70 : 62);
                    Quarter(_coast * 16, 7, 46);
                    Quarter(_coast * -146, 11, _coast == 1 ? 82 : 89);
                }
                var mesh = new Mesh { name = name + " skyline" };
                mesh.SetVertices(_points);
                mesh.SetColors(_colors);
                mesh.SetUVs(0,_facades);
                mesh.SetTriangles(_triangles,0);
                mesh.RecalculateNormals();
                mesh.UploadMeshData(true);
                return mesh;
            }

            // Two staggered rows of seafront hotels and taller offices behind.
            // Keep footprints apart and leave the easternmost end open to the sea.
            private void Quarter(float centre, int count, float highest)
            {
                int peak = count / 2;
                for (int i = 0; i < count; i++)
                {
                    int offset = i - peak;
                    bool front = (offset & 1) != 0;
                    float x = centre + offset * 11.65f + Range(-1.45f,1.45f);
                    float z = front ? Range(39f,53f) : Range(81f,107f);
                    float width = Range(12f,17.8f);
                    float depth = Range(11f,19f);
                    float grade = Height(x,z + depth * .5f);
                    float scale = 1f - .49f * Mathf.Abs(offset) / peak;
                    float h = highest * scale * (front ? Range(.34f,.62f) : Range(.72f,.96f));
                    if (offset == 0) h = highest;
                    float top = Mathf.Max(grade + 10f, h);
                    _buildingKey = Range(0,1);
                    var stone = Color.Lerp(new Color(.23f,.21f,.168f),new Color(.53f,.47f,.368f),Range(0,1));
                    var slate = Color.Lerp(new Color(.036f,.068f,.09f),new Color(.116f,.182f,.208f),Range(0,1));
                    var metal = new Color(.19f,.213f,.214f);
                    float roof = top;
                    if (front)
                    {
                        // The stepped terraces project beyond a recessed glass core.
                        bool curved = i % 4 >= 2;
                        int storeys = Mathf.Max(3,Mathf.RoundToInt((top-grade)/3.55f));
                        float step = (top - grade) / storeys;
                        Volume(x,z,width,depth,-1,top,slate,1,curved);
                        for (int floor = 1; floor <= storeys; floor++)
                        {
                            float y = grade + floor * step;
                            float overhang = curved ? .76f : .48f;
                            Volume(x,z-overhang,width+2*overhang,depth+overhang,y-.35f,y,
                                stone,0,curved);
                        }
                        float edge = curved ? x : x + width*.32f;
                        Volume(edge,z-.19f,width*.17f,depth*.64f,-1,top+1.6f,stone*.76f);
                        Volume(x,z+2,width*.65f,depth*.67f,top,top+2.7f,slate,2);
                        Volume(x,z+1.2f,width*.73f,depth*.74f,top+2.7f,top+3.14f,stone);
                    }
                    else if (offset == 0)
                    {
                        // A landmark with chamfered corners, a two-stage crown
                        // and a slender aerial marks the middle of each district.
                        Volume(x,z,width,depth,-1,top,slate,2,true);
                        for(int side=-1;side<=1;side+=2)
                            Volume(x + side*width*.31f,z-.4f,.61f,depth*.83f,-1,top+1.8f,metal);
                        Volume(x,z-1,width+1.3f,depth+1.35f,top-1,top,metal,0,true);
                        Volume(x,z+1,width*.78f,depth*.78f,top,top+4.8f,slate,1,true);
                        Volume(x,z+2.1f,width*.51f,depth*.5f,top+4.8f,top+7.6f,metal,0,true);
                        Volume(x,z+depth*.4f,.4f,.4f,top+7.6f,top+16.4f,slate);
                        roof += 7.6f;
                    }
                    else
                    {
                        bool hotel = i % 3 == 2;
                        var frame = hotel ? stone : slate;
                        Volume(x,z,width,depth,-1,top,frame,hotel ? 1 : 2);
                        if (hotel)
                            Volume(x-width*.36f,z-.65f,width*.19f,depth*.9f,-1,top+2f,stone*.8f);
                        else
                        {
                            float low = top * Range(.64f,.83f);
                            Volume(x+width*.22f,z-4,width*.62f,depth*.52f,-1,low,metal,2);
                            Volume(x+width*.22f,z-4.24f,width*.65f,depth*.54f,low,low+.65f,slate);
                        }
                        Volume(x,z-.25f,width+.55f,depth+.52f,top-.8f,top,frame*.8f);
                        Volume(x,z+1.4f,width*.61f,depth*.64f,top,top+3.5f,slate,2);
                        roof += 3.5f;
                    }
                    if (!front)
                        Volume(x-width*.07f,z+depth*.42f,width*.28f,depth*.23f,roof,roof+Range(1f,2f),metal);
                }
            }

            // Flat normals for the individual elevations and a shallow bevel
            // on the glass towers. The visible faces enclose a common roof.
            private void Volume(float x,float z,float width,float depth,float bottom,float top,
                Color tint, int style=0,bool bevel=false)
            {
                float half = width*.5f;
                float cut = Mathf.Min(width,depth)*.19f;
                var a = new Vector3(x-half,bottom,z);
                var b = a + Vector3.right * width;
                var c = b + Vector3.forward * depth;
                var d = a + Vector3.forward * depth;
                int start = _points.Count;
                float height = top-bottom;
                if (bevel)
                {
                    var dx = Vector3.right * cut;
                    var dz = Vector3.forward * cut;
                    Elevation(a+dx,b-dx,height,tint,style);
                    Elevation(b-dx,b+dz,height,tint,style);
                    Elevation(b+dz,c-dz,height,tint,style);
                    Elevation(c-dz,c-dx,height,tint,style);
                    Elevation(c-dx,d+dx,height,tint,style);
                    Elevation(d+dx,d-dz,height,tint,style);
                    Elevation(d-dz,a+dz,height,tint,style);
                    Elevation(a+dz,a+dx,height,tint,style);
                }
                else
                {
                    Elevation(a,b,height,tint,style);
                    Elevation(b,c,height,tint,style);
                    Elevation(c,d,height,tint,style);
                    Elevation(d,a,height,tint,style);
                }
                int roof = _points.Count;
                for (int i=start+1; i<roof; i+=4)
                {
                    int vertex = _points.Count;
                    Vertex(_points[i],tint*.87f);
                    _facades.Add(Vector4.zero);
                    if (vertex >= roof+2) Face(roof,vertex,vertex-1);
                }
            }

            private void Elevation(Vector3 a, Vector3 b, float height, Color tint, int style)
            {
                float columns = style == 0 ? 1 : Mathf.Max(1,Mathf.Round(Vector3.Distance(a,b) / 2.25f));
                float floors = Mathf.Max(1,Mathf.Round(height / 3.55f));
                int v = _points.Count;
                Vertex(a,tint);
                Vertex(a + Vector3.up*height,tint);
                Vertex(b + Vector3.up*height,tint);
                Vertex(b,tint);
                _facades.Add(new Vector4(0,0,style,_buildingKey));
                _facades.Add(new Vector4(0,floors,style,_buildingKey));
                _facades.Add(new Vector4(columns,floors,style,_buildingKey));
                _facades.Add(new Vector4(columns,0,style,_buildingKey));
                Face(v,v+1,v+2);
                Face(v,v+2,v+3);
            }

            private void Vertex(Vector3 point, Color color)
            {
                _points.Add(point);
                _colors.Add(color);
            }

            private void Face(int a, int b, int c)
            {
                _triangles.Add(a);
                _triangles.Add(b);
                _triangles.Add(c);
            }
        }
    }
}
