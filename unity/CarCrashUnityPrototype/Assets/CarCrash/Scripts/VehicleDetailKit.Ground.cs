using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace CarCrash
{
    internal sealed partial class VehicleDetailKit
    {
        private ArcadeVehicleController _driver;
        private Mesh _shade;
        private Material _shadeSurface;

        // The body and four small contact patches share one static mesh.
        // Draw it on the pavement independently of suspension and body roll.
        private void FitGroundShade(GarageVehicle spec)
        {
            if (!_chassis.TryGetComponent(out _driver)) return;
            var shader = Resources.Load<Shader>("ContactShade");
            if (shader == null || !shader.isSupported) return;
            _shadeSurface = new Material(shader) { name = "Vehicle contact" };
            _materials.Add(_shadeSurface);
            var points = new List<Vector3>(24);
            var coords = new List<Vector3>(24);
            var indices = new List<int>(36);
            void Patch(float x, float z, float width, float depth, float density)
            {
                int start = points.Count;
                for (int i = 0; i < 4; i++)
                {
                    float u = i < 2 ? -1f : 1f, v = i == 0 || i == 3 ? -1f : 1f;
                    points.Add(new Vector3(x + u * width, 0, z + v * depth));
                    coords.Add(new Vector3(u, v, density));
                }
                indices.Add(start); indices.Add(start + 1); indices.Add(start + 2);
                indices.Add(start); indices.Add(start + 2); indices.Add(start + 3);
            }
            float w = spec.size.x, length = spec.size.z;
            float strength = spec.id == "monster" ? .21f : .49f;
            Patch(0, -.31f * length, .79f * w, .39f * length, strength);
            Patch(0, .22f * length, .76f * w, .44f * length, strength);
            foreach (var p in spec.wheelCenters)
                Patch(p.x, p.z, spec.wheelRadius * .95f, spec.wheelRadius * 1.45f, .61f);
            _shade = new Mesh { name = "Undercarriage" };
            _shade.SetVertices(points);
            _shade.SetUVs(0, coords);
            _shade.SetTriangles(indices, 0);
            _atlasMeshes.Add(_shade);
        }

        private static bool Pavement(WheelCollider wheel, out float height)
        {
            height = 0;
            if (wheel == null || !wheel.enabled || !wheel.GetGroundHit(out var hit) ||
                hit.normal.y < .998f || hit.collider is not MeshCollider || hit.collider.attachedRigidbody != null)
                return false;
            height = hit.point.y;
            return true;
        }

        private void LateUpdate()
        {
            if (_shade == null || !_driver.isActiveAndEnabled || _driver.StuntFlight ||
                !Pavement(_driver.rearLeftCollider, out float left) ||
                !Pavement(_driver.rearRightCollider, out float right)) return;
            var position = _chassis.position;
            position.y = Mathf.Min(left, right) + .027f;
            var forward = Vector3.ProjectOnPlane(_chassis.forward, Vector3.up);
            if (forward.sqrMagnitude < .5f) return;
            var draw = new RenderParams(_shadeSurface) { shadowCastingMode = ShadowCastingMode.Off,
                receiveShadows = false, lightProbeUsage = LightProbeUsage.Off };
            Graphics.RenderMesh(draw, _shade, 0, Matrix4x4.TRS(position, Quaternion.LookRotation(forward), Vector3.one));
        }
    }
}
