using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    internal sealed partial class VehicleDetailKit
    {
        private Material _lensMaterial;
        private List<Vector3> _lensPoints, _lensUvs;

        // Use one depth-tested draw for the whole cluster. Keep each aperture
        // parallel to the lens so its glow foreshortens in a side view.
        private void LensGlow(float x, float y, float z, float width, float height,
            bool reverse = false, bool stopOnly = false)
        {
            _lensPoints ??= new List<Vector3>(24);
            _lensUvs ??= new List<Vector3>(24);
            for (int corner = 0; corner < 4; corner++)
            {
                float u = corner < 2 ? -1f : 1f, v = corner == 0 || corner == 3 ? -1f : 1f;
                _lensPoints.Add(new Vector3(x + u * width * .5f, y + v * height * .5f, z));
                _lensUvs.Add(new Vector3(u, v, reverse ? 1f : stopOnly ? 2f : 0f));
            }
        }

        private void FitLensGlows()
        {
            if (_lensPoints == null) return;
            var shader = Resources.Load<Shader>("RearLens");
            if (shader == null || !shader.isSupported) return;
            var mesh = new Mesh { name = "Rear lens highlights" };
            mesh.SetVertices(_lensPoints);
            mesh.SetUVs(0, _lensUvs);
            var triangles = new int[_lensPoints.Count / 4 * 6];
            for (int i = 0, j = 0; i < _lensPoints.Count; i += 4, j += 6)
            {
                triangles[j] = triangles[j + 3] = i;
                triangles[j + 1] = i + 1;
                triangles[j + 2] = triangles[j + 4] = i + 2;
                triangles[j + 5] = i + 3;
            }
            mesh.triangles = triangles;
            _lensPoints = _lensUvs = null;
            _atlasMeshes.Add(mesh);
            _lensMaterial = new Material(shader) { name = "Rear lens highlights" };
            _materials.Add(_lensMaterial);
            var lenses = new GameObject(mesh.name, typeof(MeshFilter), typeof(MeshRenderer));
            lenses.transform.SetPositionAndRotation(_chassis.position, _chassis.rotation);
            lenses.transform.SetParent(transform, true);
            lenses.GetComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = lenses.GetComponent<MeshRenderer>();
            renderer.sharedMaterial = _lensMaterial;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            renderer.lightProbeUsage = LightProbeUsage.Off;
            renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        }
    }
}
