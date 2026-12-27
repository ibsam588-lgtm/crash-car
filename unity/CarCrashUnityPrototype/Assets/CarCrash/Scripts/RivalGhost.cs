using UnityEngine;

namespace CarCrash
{
    // Non-contact rivals keep their actual race position. Fade their silhouette
    // only when the two oriented footprints approach or overlap.
    public sealed class RivalGhost : MonoBehaviour
    {
        private static readonly int Coverage = Shader.PropertyToID("_Coverage");
        private Transform _driver;
        private Vector3 _ownHalf, _driverHalf;
        private Material _shell;
        private (Renderer renderer, Material[] original, Material[] ghost, bool hidden)[] _parts;
        public bool Active { get; private set; }

        internal void Initialize(Transform driver, Vector3 size, Color paint)
        {
            _driver = driver;
            _ownHalf = size * .5f;
            _driverHalf = (driver.GetComponent<VehicleGarage>()?.Current?.size ?? new Vector3(2, 1.5f, 4.6f)) * .5f;
            var shader = Resources.Load<Shader>("RivalGhost");
            if (shader != null && shader.isSupported)
            {
                _shell = new Material(shader) { name = "Non-contact rival" };
                _shell.SetColor("_Livery", paint);
            }
            var pieces = GetComponentsInChildren<Renderer>(true);
            _parts = new (Renderer, Material[], Material[], bool)[pieces.Length];
            for (var i = 0; i < pieces.Length; i++)
            {
                var original = pieces[i].sharedMaterials;
                // Glow billboards and the ground shadow must not become solid quads.
                Material[] ghost = null;
                if (_shell != null && System.Array.Exists(original, m => m != null && m.renderQueue < 2500))
                {
                    ghost = new Material[original.Length];
                    System.Array.Fill(ghost, _shell);
                }
                _parts[i] = (pieces[i], original, ghost, pieces[i].forceRenderingOff);
            }
        }

        private void LateUpdate()
        {
            if (_driver == null) return;
            var gap = transform.position - _driver.position;
            var distance = 10f;
            if (gap.sqrMagnitude < 144f)
            {
                // Each car projects a different width on a cross street. Checking
                // both pairs of axes keeps side-by-side grid starts opaque.
                var side = transform.right;
                var front = transform.forward;
                var theirSide = _driver.right;
                var theirFront = _driver.forward;
                distance = Mathf.Max(
                    Clearance(gap, side, front, _ownHalf, theirSide, theirFront, _driverHalf),
                    Clearance(gap, theirSide, theirFront, _driverHalf, side, front, _ownHalf));
            }
            // Hysteresis avoids swapping materials back and forth at equal speeds.
            var close = distance < (Active ? .72f : .5f);
            if (close != Active) SetGhost(close);
            if (close && _shell != null)
                _shell.SetFloat(Coverage, Mathf.Lerp(.16f, .56f, Mathf.SmoothStep(0f, 1f, (distance + 1f) / 1.7f)));
        }

        private static float Clearance(Vector3 gap, Vector3 side, Vector3 front, Vector3 half,
            Vector3 otherSide, Vector3 otherFront, Vector3 other)
        {
            float width = Mathf.Abs(Vector3.Dot(side, otherSide)) * other.x + Mathf.Abs(Vector3.Dot(side, otherFront)) * other.z;
            float length = Mathf.Abs(Vector3.Dot(front, otherSide)) * other.x + Mathf.Abs(Vector3.Dot(front, otherFront)) * other.z;
            return Mathf.Max(Mathf.Abs(Vector3.Dot(gap, side)) - half.x - width,
                Mathf.Abs(Vector3.Dot(gap, front)) - half.z - length);
        }

        private void SetGhost(bool visible)
        {
            Active = visible;
            foreach (var part in _parts)
            {
                if (part.renderer == null) continue;
                if (part.ghost == null) part.renderer.forceRenderingOff = visible || part.hidden;
                else part.renderer.sharedMaterials = visible ? part.ghost : part.original;
            }
        }

        private void OnDisable()
        {
            if (Active) SetGhost(false);
        }

        private void OnDestroy()
        {
            if (_shell != null) Destroy(_shell);
        }
    }
}
