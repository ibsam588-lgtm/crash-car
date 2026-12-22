using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    internal static class DriverHelmet
    {
        private static Mesh _shell;
        private static Material _finish;
        private static readonly Color[] TeamColors =
        {
            new Color32(44,218,199,255), new Color32(255,161,44,255), new Color32(255,72,98,255)
        };

        internal static void Fit(Transform seat, int team, int outfit)
        {
            if (_shell == null) _shell = Build();
            if (_finish == null)
            {
                var shader = Resources.Load<Shader>("HelmetFinish");
                if (shader == null || !shader.isSupported) return;
                _finish = new Material(shader) { name="Team helmet" };
            }
            var helmet = new GameObject("Competition helmet", typeof(MeshFilter), typeof(MeshRenderer));
            helmet.transform.SetParent(seat,false);
            helmet.GetComponent<MeshFilter>().sharedMesh=_shell;
            var renderer=helmet.GetComponent<MeshRenderer>();
            renderer.sharedMaterial=_finish;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            var block=new MaterialPropertyBlock();
            block.SetColor("_Team",outfit == 0 ? TeamColors[team] : VehicleCabinOccupant.Fabrics[outfit]);
            block.SetFloat("_Design",team);
            renderer.SetPropertyBlock(block);
        }

        private static Mesh Build()
        {
            var vertices=new List<Vector3>();
            var uv=new List<Vector2>();
            var indices=new List<int>();
            const int slices=64;
            // Contoured shell in millimetres relative to the driver's eye line.
            // Each ring gives height, half width, rear depth and chin/visor projection.
            var rings=new (float y,float w,float back,float front)[] {
                (-135,62,67,83),(-132,89,80,131),(-125,107,94,155),(-116,111,99,160),
                (-101,115,111,165),(-69,123,127,161),(-59,125,131,152),(-53,126,133,153),
                (-48,127,135,158),(-28,129,139,162),(7,130,140,160),(29,129,138,154),
                (36,128,136,148),(40,130,135,152),(46,129,133,151),(62,124,129,136),
                (84,114,120,118),(103,99,105,100),(120,79,87,77),(132,54,65,52),
                (139,25,33,24),(141,0,0,0)
            };
            for(int row=0; row<rings.Length;row++)
            {
                var ring=rings[row];
                for(int i=0; i<=slices; i++)
                {
                    float angle=(i/(float)slices-.5f)*Mathf.PI*2;
                    var c=Mathf.Cos(angle);
                    var s=Mathf.Sin(angle);
                    var z=c*(c>0 ? ring.front : ring.back);
                    float y=ring.y;
                    if (y < -55) y+=Mathf.Clamp01((-y-55)/70)*20*(1-c);
                    vertices.Add(new Vector3(s*ring.w,y,z)*.001f);
                    uv.Add(new Vector2(angle,y/140f));
                    if(i==0 || row==0)continue;
                    var k=vertices.Count-1;
                    indices.Add(k-slices-2);indices.Add(k-slices-1);indices.Add(k);
                    indices.Add(k);indices.Add(k-1);indices.Add(k-slices-2);
                }
            }
            var mesh=new Mesh { name="Full face touring helmet" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);
            mesh.RecalculateNormals();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
