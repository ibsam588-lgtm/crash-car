using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    public sealed class TrafficCrashVisual : MonoBehaviour
    {
        public Transform visualRoot;
        public int maximumDetachedParts = 3;
        public bool IsCrushed { get; private set; }

        private readonly List<Transform> _detachable = new();
        private readonly HashSet<int> _detachedIds = new();
        private readonly List<(Renderer panel, int slot)> _paint = new();
        private MaterialPropertyBlock _mark;
        private readonly List<(MeshFilter filter, Mesh original, Mesh damaged)> _crushedMeshes = new();

        private void Awake()
        {
            if (visualRoot == null && transform.childCount > 0)
            {
                visualRoot = transform.GetChild(0);
            }

            if (visualRoot == null)
            {
                return;
            }

            var slots = new List<Material>();
            foreach (var panel in visualRoot.GetComponentsInChildren<MeshRenderer>(true))
            {
                panel.GetSharedMaterials(slots);
                for (var i = 0; i < slots.Count; i++)
                    if (slots[i] != null && slots[i].HasProperty("_ImpactMark")) _paint.Add((panel, i));
            }
            foreach (var candidate in visualRoot.GetComponentsInChildren<Transform>(true))
            {
                if (candidate == visualRoot ||
                    !IsDetachableName(candidate.name) ||
                    (candidate.parent != null && IsDetachableName(candidate.parent.name)))
                {
                    continue;
                }

                _detachable.Add(candidate);
            }
        }

        public void ApplyImpact(Vector3 point, Vector3 relativeVelocity, float impactKmh, int chainDepth,
            Vector3 normal = default)
        {
            // A fast sideswipe should scrape the paint without tearing off the bumper.
            var closing = normal.sqrMagnitude < .01f ? impactKmh :
                Mathf.Min(impactKmh, Mathf.Abs(Vector3.Dot(relativeVelocity, normal)) * 3.6f);
            MarkPaint(point, Mathf.InverseLerp(12f, 100f, impactKmh));
            if (!IsCrushed && closing > 38f && TryGetComponent<Rigidbody>(out var body) && body.mass < 3000f)
                DeformShell(point, Mathf.InverseLerp(38f, 115f, closing), false);
            if (closing < 58f || maximumDetachedParts <= 0) return;

            var partCount = Mathf.Clamp(1 + Mathf.FloorToInt((closing - 58f) / 48f), 1, maximumDetachedParts);
            _detachable.Sort((left, right) =>
                DistanceToPoint(left, point).CompareTo(DistanceToPoint(right, point)));

            var detached = 0;
            foreach (var part in _detachable)
            {
                if (detached >= partCount || part == null || _detachedIds.Contains(part.GetInstanceID()))
                {
                    continue;
                }

                if (DistanceToPoint(part, point) > Mathf.Lerp(1.1f, 1.95f, closing / 180f)) break;
                DetachPart(part, point, relativeVelocity, closing, chainDepth);
                detached += 1;
            }
        }

        internal void CrushShell(Vector3 worldPoint, float strength)
        {
            DeformShell(worldPoint, strength, true);
        }

        private void DeformShell(Vector3 worldPoint, float strength, bool crush)
        {
            if (visualRoot == null || _crushedMeshes.Count > 0 || !TryGetComponent<BoxCollider>(out var hull)) return;

            var contact = transform.InverseTransformPoint(worldPoint) - hull.center;
            var halfSize = hull.size * .5f;
            var alongLength = Mathf.Abs(contact.z / halfSize.z) >= Mathf.Abs(contact.x / halfSize.x);
            var strikeAxis = alongLength ? Vector3.forward * Mathf.Sign(contact.z) : Vector3.right * Mathf.Sign(contact.x);
            var extent = alongLength ? halfSize.z : halfSize.x;
            var crushDepth = Mathf.Min(extent * .4f, crush ? .63f : .28f) * strength;
            var radius = Mathf.Lerp(.72f, 1.5f, strength);
            var radiusSq = radius * radius;
            var budget = 30000;

            foreach (var filter in visualRoot.GetComponentsInChildren<MeshFilter>())
            {
                var source = filter.sharedMesh;
                if (source == null || !source.isReadable || IsWheelPart(filter.transform)) continue;
                // Large models still show the shader scuff. Bound the CPU and allocation
                // cost of regular dents when several vehicles collide in the same frame.
                if (!crush && (source.vertexCount > budget || !filter.TryGetComponent<Renderer>(out var panel) ||
                    panel.bounds.SqrDistance(worldPoint) > radiusSq)) continue;

                var meshToHull = transform.worldToLocalMatrix * filter.transform.localToWorldMatrix;
                var hullToMesh = meshToHull.inverse;
                var vertices = source.vertices;
                var changed = false;
                for (var i = 0; i < vertices.Length; i++)
                {
                    var local = meshToHull.MultiplyPoint3x4(vertices[i]);
                    var offset = local - hull.center;
                    if (!crush)
                    {
                        var delta = offset - contact;
                        var falloff = 1f - delta.sqrMagnitude / radiusSq;
                        if (falloff <= 0f) continue;
                        // A pressed-in center and a lifted lip along the crease.
                        var dent = falloff * falloff * crushDepth;
                        local -= strikeAxis * dent;
                        local.y += dent * Mathf.Clamp(delta.y * 2f, -.22f, .36f);
                        vertices[i] = hullToMesh.MultiplyPoint3x4(local);
                        changed = true;
                        continue;
                    }
                    var edge = Vector3.Dot(offset, strikeAxis) / extent;
                    var buckle = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(.16f, .98f, edge));
                    if (buckle <= .001f) continue;

                    var upperPanel = Mathf.InverseLerp(-halfSize.y * .18f, halfSize.y, offset.y);
                    local -= strikeAxis * (crushDepth * buckle);
                    local.y -= Mathf.Min(.39f, halfSize.y * .61f) * buckle * strength * upperPanel;
                    vertices[i] = hullToMesh.MultiplyPoint3x4(local);
                    changed = true;
                }
                budget -= vertices.Length;
                if (!changed) continue;

                var damaged = Instantiate(source);
                damaged.name = source.name + " / crumpled";
                damaged.vertices = vertices;
                damaged.RecalculateNormals();
                damaged.RecalculateBounds();
                damaged.UploadMeshData(true);
                filter.sharedMesh = damaged;
                _crushedMeshes.Add((filter, source, damaged));
            }
            IsCrushed = crush && _crushedMeshes.Count > 0;
        }

        internal void RestoreCrush()
        {
            foreach (var (filter, original, damaged) in _crushedMeshes)
            {
                if (filter != null && filter.sharedMesh == damaged) filter.sharedMesh = original;
                Destroy(damaged);
            }
            _crushedMeshes.Clear();
            IsCrushed = false;
        }

        private void OnDestroy() => RestoreCrush();

        internal void RestoreDamage()
        {
            RestoreCrush();
            if (_mark != null) MarkPaint(Vector3.zero, 0f);
            foreach (var part in _detachable)
                if (part != null && _detachedIds.Contains(part.GetInstanceID())) part.gameObject.SetActive(true);
            _detachedIds.Clear();
        }

        private bool IsWheelPart(Transform part)
        {
            for (var current = part; current != visualRoot && current != null; current = current.parent)
                if (current.name.Contains("Wheel", StringComparison.OrdinalIgnoreCase) ||
                    current.name.Contains("Tyre", StringComparison.OrdinalIgnoreCase)) return true;
            return false;
        }

        private void MarkPaint(Vector3 point, float strength)
        {
            if (_paint.Count == 0) return;
            _mark ??= new MaterialPropertyBlock();
            foreach (var (panel, slot) in _paint)
            {
                if (panel == null) continue;
                var local = strength > 0f ? panel.transform.InverseTransformPoint(point) : Vector3.zero;
                // Preserve the per-slot TrafficLivery color and leave glass and wheels alone.
                panel.GetPropertyBlock(_mark, slot);
                _mark.SetVector("_ImpactMark", new Vector4(local.x, local.y, local.z, strength));
                panel.SetPropertyBlock(_mark, slot);
            }
        }

        private void DetachPart(Transform part, Vector3 point, Vector3 relativeVelocity, float impactKmh, int chainDepth)
        {
            if (!part.gameObject.activeSelf) return;
            _detachedIds.Add(part.GetInstanceID());
            // Throw a disposable copy so recycling restores the complete vehicle.
            var original = part;
            part = Instantiate(original, original.parent, false);
            // Debris can outlive the recycled vehicle and its short-lived dent meshes.
            if (_crushedMeshes.Count > 0)
                foreach (var piece in part.GetComponentsInChildren<MeshFilter>())
                    foreach (var (_, source, damaged) in _crushedMeshes)
                        if (piece.sharedMesh == damaged) piece.sharedMesh = source;
            original.gameObject.SetActive(false);
            part.SetParent(null, true);

            var bounds = LocalBounds(part);
            var collider = part.GetComponent<Collider>();
            if (collider == null)
            {
                var box = part.gameObject.AddComponent<BoxCollider>();
                box.center = bounds.center;
                box.size = bounds.size;
                collider = box;
            }

            var body = part.GetComponent<Rigidbody>();
            if (body == null)
            {
                body = part.gameObject.AddComponent<Rigidbody>();
            }

            // Debris can tumble along the pavement without wedging between the two
            // chassis. Only these disposable panel contacts are excluded.
            if (TryGetComponent<Collider>(out var hull)) Physics.IgnoreCollision(collider, hull);
            var driver = GetComponent<MovingTrafficObstacle>()?.observer;
            if (driver != null)
                foreach (var other in driver.GetComponentsInChildren<Collider>())
                    if (other.enabled && !other.isTrigger) Physics.IgnoreCollision(collider, other);
            body.mass = Mathf.Clamp(Vector3.Scale(bounds.size, part.lossyScale).magnitude * 7f, 3f, 38f);
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
            var velocityDirection = relativeVelocity.sqrMagnitude > 0.01f ? relativeVelocity.normalized : transform.forward;
            var chainLift = 0.18f + Mathf.Min(chainDepth, 4) * 0.035f;
            var forceDirection = (velocityDirection + Vector3.up * chainLift).normalized;
            body.AddForceAtPosition(forceDirection * Mathf.Clamp(impactKmh * 0.11f, 5f, 24f), point, ForceMode.Impulse);
            body.AddTorque(new Vector3(0.7f, 1.1f, 0.8f) * body.mass, ForceMode.Impulse);
            Destroy(part.gameObject, 7f);
        }

        private static Bounds LocalBounds(Transform root)
        {
            // World AABBs overestimate the depth of a long bumper on a turning car.
            var bounds = new Bounds();
            var initialized = false;
            foreach (var renderer in root.GetComponentsInChildren<Renderer>(true))
            {
                var toRoot = root.worldToLocalMatrix * renderer.localToWorldMatrix;
                var box = renderer.localBounds;
                for (var i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? box.min.x : box.max.x,
                        (i & 2) == 0 ? box.min.y : box.max.y, (i & 4) == 0 ? box.min.z : box.max.z);
                    var local = toRoot.MultiplyPoint3x4(corner);
                    if (!initialized) bounds = new Bounds(local, Vector3.zero);
                    else bounds.Encapsulate(local);
                    initialized = true;
                }
            }
            bounds.size = Vector3.Max(bounds.size, Vector3.one * .001f);
            return bounds;
        }

        private static float DistanceToPoint(Transform candidate, Vector3 point)
        {
            var renderer = candidate.GetComponentInChildren<Renderer>(true);
            return renderer != null
                ? Vector3.Distance(renderer.bounds.ClosestPoint(point), point)
                : Vector3.Distance(candidate.position, point);
        }

        private static bool IsDetachableName(string name)
        {
            if (name.StartsWith("Damage_Windshield_Crack", StringComparison.Ordinal))
            {
                return false;
            }

            return name.StartsWith("Damage_", StringComparison.Ordinal) ||
                   name.Contains("Mirror", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("Bumper", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("Splitter", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("Diffuser", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("Headlamp", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("TailLamp", StringComparison.OrdinalIgnoreCase) ||
                   name.Contains("Endplate", StringComparison.OrdinalIgnoreCase);
        }
    }
}
