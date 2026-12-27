using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    internal sealed class StuntRamps
    {
        internal const float Length = 11f;
        // The map, approach guidance and physical decks must share their headings.
        internal static readonly (string name, Vector3 position, float yaw, float width)[] Specs =
        {
            ("Old Town launch", new Vector3(2.3f, .026f, 14), 0f, 4.1f),
            ("Apex entrance jump", new Vector3(-216, .025f, 536), 0f, 6f),
            ("Apex return jump", new Vector3(-196, .025f, 572), 180f, 5f)
        };
        private const float Height = 1.36f;
        private readonly GameObject _root = new("Free Drive / jump ramps");
        private readonly Material _paint = new(Resources.Load<Shader>("ShopfrontFinish")) { name = "Apex fluorescent deck" };
        private readonly Mesh _mesh;
        internal readonly Transform[] Decks;

        internal StuntRamps()
        {
            _root.SetActive(false);
            _mesh = BuildDeck();
            Decks = new Transform[Specs.Length];
            for (int i = 0; i < Specs.Length; i++)
            {
                var spec = Specs[i];
                Decks[i] = Install(spec.name, spec.position, spec.yaw, spec.width);
            }
        }

        internal void SetActive(bool active)
        {
            if (_root.activeSelf != active) _root.SetActive(active);
        }

        private Transform Install(string name, Vector3 position, float yaw, float width)
        {
            var obj = new GameObject(name, typeof(MeshFilter), typeof(MeshRenderer));
            var deck = obj.transform;
            deck.SetParent(_root.transform, false);
            deck.SetPositionAndRotation(position, Quaternion.Euler(0, yaw, 0));
            deck.localScale = new Vector3(width, 1, 1);
            obj.GetComponent<MeshFilter>().sharedMesh = _mesh;
            obj.GetComponent<MeshRenderer>().sharedMaterial = _paint;

            // A continuous sloped collider carries every wheel up to the lip.
            // Backstop closes the vertical face when approaching in reverse.
            var incline = new GameObject("Takeoff surface").transform;
            incline.SetParent(deck, false);
            incline.localRotation = Quaternion.Euler(-Mathf.Atan2(Height, Length) * Mathf.Rad2Deg, 0, 0);
            var plate = incline.gameObject.AddComponent<BoxCollider>();
            plate.size = new Vector3(1, .34f, Mathf.Sqrt(Length * Length + Height * Height));
            plate.center = new Vector3(0, -.17f, plate.size.z * .5f);
            var back = obj.AddComponent<BoxCollider>();
            back.size = new Vector3(1, Height - .14f, .2f);
            back.center = new Vector3(0, back.size.y * .5f, Length - .1f);
            return deck;
        }

        // One mesh and one draw per ramp. Vertex alpha drives the night-time edge lights.
        private static Mesh BuildDeck()
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color>();
            var indices = new List<int>();
            Color frame = new(.055f, .085f, .105f, .02f), rubber = new(.115f, .153f, .176f, .035f);
            Color coral = new(.98f, .17f, .07f, .34f), ivory = new(.97f, .88f, .62f, .27f);
            Color aqua = new(.08f, .88f, .76f, .68f);

            void Quad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color color)
            {
                var n = vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                for (var i = 0; i < 4; ++i) colors.Add(color);
                indices.Add(n); indices.Add(n+1); indices.Add(n+2);
                indices.Add(n); indices.Add(n+2); indices.Add(n+3);
            }
            Vector3 Top(float x, float z, float lift = 0) => new(x, z * Height / Length + lift, z);
            void Stripe(float left, float right, float start, float end, Color color, float lift = .012f)
            {
                Quad(Top(left,start,lift), Top(left,end,lift), Top(right,end,lift), Top(right,start,lift), color);
            }

            Stripe(-.5f, .5f, 0, Length, rubber, 0);
            var left = new Vector3(-.5f, 0, Length);
            var right = new Vector3(.5f, 0, Length);
            Quad(left, right, Top(.5f, Length), Top(-.5f, Length), frame);
            Quad(Top(-.5f, 0), left, Top(-.5f, Length), Top(-.5f, 0), frame);
            Quad(Top(.5f, 0), Top(.5f, Length), right, Top(.5f, 0), frame);
            for (var i = 0; i < 44; i++)
                Stripe(-.42f, .42f, i * .25f, i * .25f + .055f, frame, .005f);
            for (var i = 0; i < 10; i++)
            {
                var tint = i % 2 == 0 ? coral : ivory;
                Stripe(-.5f, -.42f, i * 1.1f, (i + 1) * 1.1f, tint);
                Stripe(.42f, .5f, i * 1.1f, (i + 1) * 1.1f, tint);
                var x = -.5f + i * .1f;
                Quad(new Vector3(x, .82f, Length + .01f), new Vector3(x + .1f, .82f, Length + .01f),
                    new Vector3(x + .1f, 1.26f, Length + .01f), new Vector3(x, 1.26f, Length + .01f), tint);
            }
            Stripe(-.402f, -.381f, 0, Length, aqua);
            Stripe(.381f, .402f, 0, Length, aqua);
            for (var i = 0; i < 4; i++)
            {
                var z = .65f + i * 2.35f;
                var tint = i == 3 ? aqua : ivory;
                Quad(Top(-.31f,z,.02f), Top(-.31f,z+.8f,.02f), Top(0,z+1.82f,.02f), Top(0,z+1.02f,.02f), tint);
                Quad(Top(0,z+1.02f,.02f), Top(0,z+1.82f,.02f), Top(.31f,z+.8f,.02f), Top(.31f,z,.02f), tint);
            }
            Stripe(-.38f, .38f, Length - .28f, Length, coral);
            var mesh = new Mesh { name = "Apex launch deck" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }

        internal void Dispose()
        {
            Object.Destroy(_mesh);
            Object.Destroy(_paint);
            Object.Destroy(_root);
        }
    }
}
