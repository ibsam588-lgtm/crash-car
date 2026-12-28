using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    // One pooled, non-colliding marker per drive. The two quads share a draw
    // call and a scaled clock, so the animation stops with the chase.
    public sealed class PursuitStar : MonoBehaviour
    {
        private static readonly int State = Shader.PropertyToID("_State");
        private CarCrashHudInput _game;
        private Mesh _mesh;
        private Material _paint;
        private float _shownAt, _lifetime, _pickedAt;
        public bool Available { get; private set; }

        internal static PursuitStar Create(CarCrashHudInput game)
        {
            var shader = Resources.Load<Shader>("PursuitStar");
            if (shader == null || !shader.isSupported) return null;
            var root = new GameObject("Wanted star pickup", typeof(MeshFilter), typeof(MeshRenderer));
            var token = root.AddComponent<PursuitStar>();
            token._game = game;
            var mesh = token._mesh = new Mesh { name = "Star and collection ring" };
            mesh.vertices = new[]
            {
                new Vector3(-2,0,-2), new Vector3(2,0,-2), new Vector3(2,0,2), new Vector3(-2,0,2),
                new Vector3(-1.7f,0,0), new Vector3(1.7f,0,0), new Vector3(1.7f,3.4f,0), new Vector3(-1.7f,3.4f,0)
            };
            mesh.SetUVs(0, new[] {
                new Vector3(-1,-1,0), new Vector3(1,-1,0), new Vector3(1,1,0), new Vector3(-1,1,0),
                new Vector3(-1,-1,1), new Vector3(1,-1,1), new Vector3(1,1,1), new Vector3(-1,1,1)
            });
            mesh.triangles = new[] { 0,1,2,0,2,3,4,5,6,4,6,7 };
            mesh.bounds = new Bounds(Vector3.up * 2.5f, new Vector3(9,7,9));
            root.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = root.GetComponent<MeshRenderer>();
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.sharedMaterial = token._paint = new Material(shader);
            token.Hide();
            return token;
        }

        internal void Show(Vector3 point, float lifetime)
        {
            transform.position = point;
            _lifetime = lifetime;
            _shownAt = Time.time;
            Available = true;
            gameObject.SetActive(true);
        }

        internal void Hide()
        {
            Available = false;
            gameObject.SetActive(false);
        }

        internal void Collect()
        {
            Available = false;
            _pickedAt = Time.time;
        }

        private void LateUpdate()
        {
            if (_game == null || _game.Phase is not (CarCrashHudInput.RunPhase.Driving or CarCrashHudInput.RunPhase.Paused))
            {
                Hide();
                return;
            }
            var elapsed = Time.time - _shownAt;
            var burst = Available ? 0f : (Time.time - _pickedAt) / .42f;
            if (burst >= 1f) { Hide(); return; }
            var axis = transform.position - _game.CameraRig.transform.position;
            axis.y = 0;
            if (axis.sqrMagnitude > .1f) transform.rotation = Quaternion.LookRotation(axis);
            var distanceScale = Mathf.Lerp(1f, 1.58f, Mathf.InverseLerp(20, 75, axis.magnitude));
            _paint.SetVector(State, new Vector4(elapsed, elapsed / _lifetime, burst, distanceScale));
        }

        private void OnDestroy()
        {
            Destroy(_paint);
            Destroy(_mesh);
        }
    }
}
