using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // A single shared, curved pair of lenses with an acetate rim and metal hinges.
    internal static class PedestrianEyewear
    {
        private static Mesh _frame;
        private static Material _finish;

        internal static void Fit(Transform root, Transform head, string character, Color tint)
        {
            if (head == null || character is not ("sam" or "maya" or "harper")) return;
            if (_finish == null)
            {
                var shader = Resources.Load<Shader>("CoastEyewear");
                if (shader == null || !shader.isSupported) return;
                _finish = new Material(shader) { name = "Polarized glass and acetate" };
            }
            // Eye centres measured from the FBX low-poly mesh in each model's
            // bind pose, in metres relative to the head pivot before walking.
            var fit = character switch
            {
                "maya" => new Vector3(.036f,.070f,.93f),
                "harper" => new Vector3(.043f,.079f,1.05f),
                _ => new Vector3(.042f,.077f,.99f)
            };
            var center = head.position + root.up * fit.x + root.forward * fit.y;
            if (_frame == null) _frame = Build();
            var pair = new GameObject("Coastal sunglasses",typeof(MeshFilter),typeof(MeshRenderer));
            pair.transform.SetPositionAndRotation(center + root.forward * .024f + root.up * .003f,root.rotation);
            pair.transform.localScale = Vector3.one * fit.z;
            pair.transform.SetParent(head,true);
            pair.GetComponent<MeshFilter>().sharedMesh = _frame;
            var renderer = pair.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _finish;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var props = new MaterialPropertyBlock();
            props.SetColor("_Glass",tint);
            renderer.SetPropertyBlock(props);
        }

        private static Mesh Build()
        {
            var vertices = new List<Vector3>();
            var uv = new List<Vector2>();
            var faces = new List<int>();
            void Vertex(Vector3 p, float kind) { vertices.Add(p * .001f); uv.Add(new Vector2(kind,p.y / 22)); }
            void Quad(int a,int b,int c,int d)
            {
                faces.Add(a);faces.Add(b);faces.Add(c);
                faces.Add(c);faces.Add(d);faces.Add(a);
            }
            void Bar(Vector3 start, Vector3 end, float height, float kind)
            {
                int baseIndex = vertices.Count;
                Vector3 edge = Vector3.Cross((end-start).normalized,Vector3.up)*1.8f;
                for (int i=0;i<8;i++)
                    Vertex((i<4 ? start : end) + edge * ((i&2)==0?1:-1)
                        + Vector3.up * ((i%4 is 1 or 2) ? height : -height),kind);
                for(int n=0;n<4;n++)
                {
                    var next = (n+1)%4;
                    Quad(baseIndex+n,baseIndex+next,baseIndex+next+4,baseIndex+n+4);
                }
            }
            Bar(new(-12,6,1),new(12,6,1),2.1f,0);
            for (int side=-1;side<=1;side+=2)
            {
                int baseIndex = vertices.Count;
                Vertex(new Vector3(side*36,-1,1),1);
                const int steps = 20;
                for (int i=0;i<steps;i++)
                {
                    float angle = i*2*Mathf.PI/steps;
                    float x = Mathf.Cos(angle), y = Mathf.Sin(angle);
                    x = Mathf.Sign(x) * Mathf.Pow(Mathf.Abs(x),.69f);
                    y = Mathf.Sign(y) * Mathf.Pow(Mathf.Abs(y),.69f);
                    var rim = new Vector3((36+x*(27+y*3))*side, -2+y*19+x*2, -3-x*4);
                    var outer = rim+new Vector3(side*x*3.5f,y*3.6f,.7f);
                    Vertex(rim,1); Vertex(rim,0); Vertex(outer,0);
                    Vertex(outer-Vector3.forward*4f,0);
                }
                for (int i=0;i<steps;i++)
                {
                    int a=baseIndex+1+i*4, b=baseIndex+1+(i+1)%steps*4;
                    faces.Add(baseIndex);faces.Add(a);faces.Add(b);
                    Quad(a+1,a+2,b+2,b+1);
                    Quad(a+2,a+3,b+3,b+2);
                }
                Bar(new(63*side,7,-8),new(70*side,7,-22),3,2);
                Bar(new(70*side,7,-22),new(73*side,6,-110),2.8f,0);
                Bar(new(73*side,6,-110),new(71*side,-12,-135),2,0);
            }
            var mesh = new Mesh { name = "Coastal sunglasses" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(faces,0);
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
