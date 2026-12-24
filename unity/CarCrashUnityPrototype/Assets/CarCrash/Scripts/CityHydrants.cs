using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace CarCrash
{
    // Baked city districts store the barrel and valve as separate static capsules.
    // Build one movable assembly per pair before the city collects its instance batches.
    internal sealed class CityHydrants : IDisposable
    {
        private readonly Mesh _mesh;
        private readonly Material _paint;
        private readonly RaycastHit[] _bumperContacts = new RaycastHit[12];
        private readonly ArcadeVehicleController _driver;
        private readonly Rigidbody _truck;
        private readonly BoxCollider _chassis;

        public CityHydrants(CityBreakableRenderer city)
        {
            var valves = new Dictionary<Vector2Int, CapsuleCollider>();
            var barrels = new List<CapsuleCollider>();
            foreach (var collider in city.GetComponentsInChildren<CapsuleCollider>())
            {
                if (collider.name == "Hydrant valve collision") valves[Cell(collider.transform)] = collider;
                if (collider.name == "Fire hydrant collision") barrels.Add(collider);
            }
            if (barrels.Count == 0) return;
            foreach (var barrel in barrels)
                if (!valves.ContainsKey(Cell(barrel.transform))) return;

            var shader = Resources.Load<Shader>("ShopfrontFinish");
            if (shader == null) return;
            _paint = new Material(shader) { name = "Hydrant enamel and iron", enableInstancing = true };
            _mesh = Casting();
            foreach (Transform child in city.transform)
                if (child.name.StartsWith("CityBatch_M_Hydrant_Red", StringComparison.Ordinal))
                    child.gameObject.SetActive(false);

            var player = Object.FindFirstObjectByType<ArcadeVehicleController>();
            if (player != null)
            {
                _driver = player;
                _truck = player.GetComponent<Rigidbody>();
                _chassis = player.GetComponent<BoxCollider>();
            }
            // Leave room on either side for the nozzles and for a car to strike
            // the barrel without also clipping a cafe table, bin or lamp post.
            var fixtures = new List<Vector3>();
            foreach (var prop in city.GetComponentsInChildren<BreakableCityProp>())
                fixtures.Add(prop.transform.position);
            foreach (var bench in city.GetComponentsInChildren<BoxCollider>())
                if (bench.name.StartsWith("Sidewalk bench seat", StringComparison.Ordinal))
                    fixtures.Add(bench.bounds.center);
            var rows = new Dictionary<Transform, List<BreakableCityProp>>();
            foreach (var barrel in barrels)
            {
                var parent = barrel.transform.parent;
                var valve = valves[Cell(barrel.transform)];
                var basePoint = barrel.transform.position - Vector3.up * (barrel.height * .5f);
                var root = new GameObject("Breakaway fire hydrant");
                root.SetActive(false);
                root.transform.SetParent(parent, false);
                root.transform.position = basePoint;
                barrel.gameObject.isStatic = valve.gameObject.isStatic = false;
                barrel.transform.SetParent(root.transform, true);
                valve.transform.SetParent(root.transform, true);
                // Keep every base on the paving, clear of the crossing and sloped kerb.
                // The western kerb rises from 9.025 to 9.875 metres out from the centreline.
                basePoint.x = CityRoadNetwork.Nearest(CityRoadNetwork.AvenueX, basePoint.x) - 10.10f;
                basePoint.y = .146f;
                basePoint.z = ClearSpot(basePoint, fixtures);
                fixtures.Add(basePoint);
                root.transform.position = basePoint;
                root.AddComponent<MeshFilter>().sharedMesh = _mesh;
                root.AddComponent<MeshRenderer>().sharedMaterial = _paint;
                // The baked barrel's rounded tip stops below the brass stem.
                // Give a raised truck bumper a vertical face to strike instead
                // of a rounded surface that can lift the whole vehicle.
                var bonnet = barrel.gameObject.AddComponent<BoxCollider>();
                bonnet.center = barrel.transform.InverseTransformPoint(basePoint + Vector3.up * .675f);
                bonnet.size = new Vector3(.16f, .18f, .16f);
                var body = root.AddComponent<Rigidbody>();
                body.mass = 43f;
                body.isKinematic = true;
                body.maxAngularVelocity = 9f;
                body.angularDamping = .8f;
                root.AddComponent<VehicleImpactMaterial>().surface = VehicleImpactSurface.Metal;
                var prop = root.AddComponent<BreakableCityProp>();
                prop.ConfigureHydrant(player != null ? player.transform : null);
                root.SetActive(true);
                if (!rows.TryGetValue(parent, out var row)) rows[parent] = row = new List<BreakableCityProp>();
                row.Add(prop);
            }
            var slot = city.batches.Length;
            Array.Resize(ref city.batches, slot + rows.Count);
            foreach (var row in rows.Values)
            {
                var bounds = new Bounds(row[0].transform.position, Vector3.one);
                foreach (var fixture in row) bounds.Encapsulate(fixture.GetComponent<Renderer>().bounds);
                city.batches[slot++] = new CityBreakableRenderer.Batch
                {
                    props = row.ToArray(), mesh = _mesh, material = _paint, bounds = bounds
                };
            }
        }

        // The truck box excludes the low bumper so it can climb ramps. Sweep
        // just that missing strip across the next physics step, in either gear.
        // This avoids strengthening the collision hull against curbs and stairs.
        public void CheckTruckBumper()
        {
            if (_chassis == null || !_chassis.enabled || _truck == null || _truck.isKinematic ||
                _driver == null || _driver.StuntFlight) return;
            var half = _chassis.size * .5f;
            var center = _chassis.center;
            var floor = center.y - half.y;
            if (floor < .46f) return;
            var rotation = _truck.rotation;
            var velocity = _truck.linearVelocity;
            var travel = velocity.magnitude;
            var along = Vector3.Dot(rotation * Vector3.forward, velocity);
            if (Mathf.Abs(along) * 3.6f < 14f || (rotation * Vector3.up).y < .85f) return;
            const float bottom = .27f;
            center.y = (floor + bottom) * .5f;
            center.z += Mathf.Sign(along) * (half.z - .09f);
            var extent = new Vector3(half.x * .95f, (floor - bottom) * .5f, .025f);
            var count = Physics.BoxCastNonAlloc(_truck.position + rotation * center, extent, velocity / travel,
                _bumperContacts, rotation, travel * Time.fixedDeltaTime + .065f, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                var hit = _bumperContacts[i];
                if (hit.rigidbody == null || hit.rigidbody == _truck || !hit.rigidbody.isKinematic ||
                    !hit.rigidbody.TryGetComponent<BreakableCityProp>(out var prop) || !prop.hydrant || prop.Broken) continue;
                var closing = -Vector3.Dot(hit.normal, velocity);
                var impulse = closing / (1f / hit.rigidbody.mass + 1f / _truck.mass);
                if (!prop.MeetsBreakThreshold(closing * 3.6f, impulse)) continue;
                prop.Strike(_driver, velocity.normalized, closing * 3.6f, hit.point, _truck.transform);
            }
        }

        private static float ClearSpot(Vector3 origin, List<Vector3> fixtures)
        {
            // Search alternate sides of the authored position in half-metre steps.
            var street = CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, origin.z);
            var z = street + Mathf.Sign(origin.z - street) * Mathf.Max(10f, Mathf.Abs(origin.z - street));
            for (int step = 0; step <= 40; step++)
            {
                float candidate = z + ((step + 1) / 2) * ((step & 1) == 0 ? -.5f : .5f);
                if (Mathf.Abs(candidate - CityRoadNetwork.Nearest(CityRoadNetwork.CrossStreetZ, candidate)) < 10f) continue;
                bool clear = true;
                foreach (var other in fixtures)
                {
                    if (Mathf.Abs(origin.x - other.x) > 1.2f || Mathf.Abs(candidate - other.z) >= 2.1f) continue;
                    clear = false;
                    break;
                }
                if (clear) return candidate;
            }
            return z;
        }

        private static Vector2Int Cell(Transform fixture) =>
            new(Mathf.RoundToInt(fixture.position.x * 10), Mathf.RoundToInt(fixture.position.z * 10));

        private static Mesh Casting()
        {
            var vertices = new List<Vector3>();
            var colors = new List<Color32>();
            var indices = new List<int>();
            var red = new Color32(178, 9, 4, 0);
            var iron = new Color32(14, 19, 22, 0);
            var brass = new Color32(192, 104, 27, 0);
            void Sleeve(Vector3 center, Vector3 axis, float radius, float topRadius, float height, Color32 color, int sides = 12)
            {
                var rotate = Quaternion.FromToRotation(Vector3.up, axis);
                var first = vertices.Count;
                for (int i = 0; i < sides; i++)
                {
                    float angle = i * Mathf.PI * 2 / sides;
                    var radial = new Vector3(Mathf.Cos(angle), 0, Mathf.Sin(angle));
                    vertices.Add(center + rotate * (radial * radius - Vector3.up * (.5f * height)));
                    vertices.Add(center + rotate * (radial * topRadius + Vector3.up * (.5f * height)));
                    colors.Add(color);
                    colors.Add(color);
                }
                for (int i = 0; i < sides; i++)
                {
                    var a = first + i * 2;
                    var b = first + (i + 1) % sides * 2;
                    indices.AddRange(new[] { a, a+1, b, b, a+1, b+1 });
                    if (i > 0 && i < sides - 1)
                        indices.AddRange(new[] { first, a, b, first+1, b+1, a+1 });
                }
            }
            void Ring(float y, float r, float top, float height, Color32 color, int n = 12) =>
                Sleeve(Vector3.up * y, Vector3.up, r, top, height, color, n);

            Ring(.035f, .19f, .18f, .07f, iron);
            Ring(.344f, .14f, .122f, .55f, red);
            Ring(.115f, .159f, .159f, .04f, red);
            Ring(.54f, .145f, .145f, .025f, brass);
            Ring(.59f, .16f, .16f, .044f, red);
            Ring(.657f, .15f, .073f, .093f, red);
            Ring(.733f, .043f, .043f, .064f, brass, 6);
            foreach (var axis in new[] { Vector3.left, Vector3.right, Vector3.forward })
            {
                var hub = Vector3.up * .435f;
                Sleeve(hub + axis * .16f, axis, .091f, .075f, .155f, red);
                Sleeve(hub + axis * .241f, axis, .092f, .092f, .04f, iron);
                Sleeve(hub + axis * .277f, axis, .041f, .041f, .04f, brass, 6);
            }
            var mesh = new Mesh { name = "Cast hydrant with brass valve stems" };
            mesh.SetVertices(vertices);
            mesh.SetColors(colors);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            return mesh;
        }

        public void Dispose()
        {
            if (_paint != null) Object.Destroy(_paint);
            if (_mesh != null) Object.Destroy(_mesh);
        }
    }
}
