using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    public sealed class CityBreakableRenderer : MonoBehaviour
    {
        [Serializable] public sealed class Batch
        {
            public Mesh mesh;
            public Material material;
            public BreakableCityProp[] props;
            public Bounds bounds;
            [NonSerialized] public bool streetPlate;
        }
        public Batch[] batches=Array.Empty<Batch>();
        private Transform _player;
        private CityTrafficSignals _signals;
        private Matrix4x4[] _matrices=new Matrix4x4[1023];
        public int InstanceCount { get; private set; }
        private CityHydrants _hydrants;
        private static readonly Vector3 PlateMount = Vector3.back * .135f;
        private StreetContactShade _contact;
        internal void RegisterTraffic(MovingTrafficObstacle car) => _contact?.RegisterTraffic(car);
        private void Awake() => _hydrants = new CityHydrants(this);
        private void FixedUpdate() => _hydrants?.CheckTruckBumper();
        private void OnDestroy()
        {
            _hydrants?.Dispose();
            _contact?.Dispose();
        }
        private void Start()
        {
            _contact = new StreetContactShade();
            var vehicle=FindFirstObjectByType<ArcadeVehicleController>();if(vehicle!=null)_player=vehicle.transform;
            _signals=GetComponent<CityTrafficSignals>();
            var unique=new HashSet<BreakableCityProp>();
            foreach (var batch in batches)
            {
                // The city mesh was baked with the plate centred inside its pole.
                // Keep the text, instanced board and fallen board on the front face.
                batch.streetPlate = batch.material != null && batch.material.name == "M_Street_Sign_Green";
                if (batch.streetPlate) batch.bounds.center += PlateMount;
                foreach (var prop in batch.props)
                {
                    if (prop == null) continue;
                    var first = unique.Add(prop);
                    if (!first && !batch.streetPlate) continue;
                    prop.Instanced = SystemInfo.supportsInstancing;
                    foreach (var renderer in prop.visibleParts)
                    {
                        if (renderer == null) continue;
                        var text = renderer.GetComponent<TextMesh>() != null;
                        renderer.forceRenderingOff = prop.Instanced && !text;
                        if (batch.streetPlate && (text || renderer.sharedMaterial == batch.material))
                            renderer.transform.localPosition += PlateMount;
                    }
                }
            }
            InstanceCount=unique.Count;
        }
        private void LateUpdate()
        {
            var observer=_player!=null ? _player.position : Vector3.zero;
            _contact?.Draw(observer);
            if(!SystemInfo.supportsInstancing)return;
            if(_signals==null)_signals=GetComponent<CityTrafficSignals>();
            foreach(var batch in batches)
            {
                if(batch.mesh==null||batch.material==null)continue;
                if(_signals!=null&&_signals.HasSignalHeads&&CityTrafficSignals.IsLegacyLens(batch.material))continue;
                var distance=(batch.bounds.ClosestPoint(observer)-observer).sqrMagnitude;if(distance>360*360)continue;
                var count=0;
                foreach(var prop in batch.props)
                {
                    if(prop==null||prop.Broken||!prop.gameObject.activeInHierarchy)continue;
                    var matrix = prop.transform.localToWorldMatrix;
                    if (batch.streetPlate) matrix *= Matrix4x4.Translate(PlateMount);
                    _matrices[count++] = matrix;
                    if(count==_matrices.Length){Draw(batch,count,distance);count=0;}
                }
                if(count>0)Draw(batch,count,distance);
            }
        }
        private void Draw(Batch batch,int count,float distance)
        {
            var parameters=new RenderParams(batch.material){worldBounds=batch.bounds,receiveShadows=true,
                shadowCastingMode=distance<115*115 ? ShadowCastingMode.On : ShadowCastingMode.Off};
            Graphics.RenderMeshInstanced(parameters,batch.mesh,0,_matrices,count);
        }
    }
}
