using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // A flock is a single cullable mesh. The shader banks each bird along
    // its own path and flexes the outer wing separately from the shoulder.
    internal sealed class CoastalGulls : MonoBehaviour
    {
        private Mesh _mesh;
        private Material _wings;

        internal static void Build(Transform root)
        {
            var shader = Resources.Load<Shader>("GullFlight");
            if (shader == null || !shader.isSupported) return;
            var flock = root.gameObject.AddComponent<CoastalGulls>();
            flock._wings = new Material(shader) {name="Herring gulls"};
            flock._mesh = Flock();
            foreach (var center in new[] {new Vector3(324,18,551),new Vector3(352,16,-244),new Vector3(331,19,132)})
            {
                var group = new GameObject("Shore birds",typeof(MeshFilter),typeof(MeshRenderer));
                group.transform.SetParent(root,false);
                group.transform.localPosition = center;
                group.GetComponent<MeshFilter>().sharedMesh = flock._mesh;
                var birds = group.GetComponent<MeshRenderer>();
                birds.sharedMaterial = flock._wings;
                birds.shadowCastingMode = ShadowCastingMode.Off;
                birds.receiveShadows = false;
                birds.lightProbeUsage = LightProbeUsage.Off;
                birds.reflectionProbeUsage = ReflectionProbeUsage.Off;
            }
        }

        private static Mesh Flock()
        {
            var points = new List<Vector3>();
            var indices = new List<int>();
            var phases = new List<Vector4>();
            var color = new List<Color32>();
            var pearl = new Color32(220,224,226,255);
            var mantle = new Color32(119,140,159,255);
            var tip = new Color32(8,13,17,255);
            for (int i=0; i<8; i++)
            {
                var flight = new Vector4(i*.37f+(i/5)*2.44f, 32+i*2.65f, (i*7)%11-5, i*1.633f);
                int Point(Vector3 v, Color32 c)
                {
                    points.Add(v);
                    color.Add(c);
                    phases.Add(flight);
                    return points.Count-1;
                }
                void Tri(int a,int b,int c)
                {
                    indices.Add(a); indices.Add(b); indices.Add(c);
                }
                int head = Point(new(0,.043f,.31f),pearl);
                int keel = Point(new(0,-.12f,0),pearl);
                int back = Point(new(0,.095f,0),mantle);
                for (int side=-1; side<=1; side+=2)
                {
                    var shoulder = Point(new(side*.094f,.02f,.071f),pearl);
                    var tail = Point(new(side*.118f,.017f,-.414f),pearl);
                    Tri(keel,head,shoulder);
                    Tri(back,shoulder,head);
                    Tri(shoulder,tail,keel);
                    Tri(shoulder,back,tail);
                    Tri(back,tail,keel);
                    var a=shoulder;
                    var b=Point(new(side*.057f,0,-.142f),mantle);
                    for(int j=1;j<=5;j++)
                    {
                        float t=j*.2f;
                        float y=.136f*Mathf.Sin(t*3.1f);
                        float leading=.11f+.12f*t-t*t*t*.42f;
                        float x=side*(.07f+t*.84f);
                        var c=Point(new(x,y,leading),j==5?tip:pearl);
                        var d=Point(new(x,y-.04f,leading-.29f*(1-t*t)),j>=4?tip:mantle);
                        Tri(a,b,c); Tri(c,b,d);
                        a=c; b=d;
                    }
                }
            }
            var mesh = new Mesh {name="Coastal flock"};
            mesh.SetVertices(points);
            mesh.SetUVs(0,phases);
            mesh.SetColors(color);
            mesh.SetTriangles(indices,0);
            mesh.bounds = new Bounds(Vector3.zero,new Vector3(110,23,87));
            mesh.UploadMeshData(true);
            return mesh;
        }

        private void OnDestroy()
        {
            if (_mesh != null) Destroy(_mesh);
            if (_wings != null) Destroy(_wings);
        }
    }
}
