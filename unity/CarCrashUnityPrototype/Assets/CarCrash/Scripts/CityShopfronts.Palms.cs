using System;
using System.Collections.Generic;
using UnityEngine;

namespace CarCrash
{
    internal sealed partial class CityShopfronts
    {
        private Material _palmLeaves;

        // Each spatial batch in the baked city already points at one of three
        // palm variants. Replace those meshes in place, including the fallback
        // renderers that become visible when a tree is knocked down.
        private void ReplantPalms(CityBreakableRenderer renderer, List<BreakableCityProp> waterfront)
        {
            var crowns = new Mesh[3];
            foreach (var batch in renderer.batches)
            {
                if (batch.material == null || batch.material.name != "M_Palm_Leaf" || batch.props.Length == 0) continue;
                var variant = batch.props[0].name switch
                {
                    "Breakaway palm tree 0" => 0, "Breakaway palm tree 1" => 1,
                    "Breakaway palm tree 2" => 2, _ => -1
                };
                if (variant < 0) continue;
                if (_palmLeaves == null)
                {
                    // The replacement mesh supplies the leaf colour, gradient and
                    // sun-bleached tips. Retain the wind, two-sided lighting and shadows.
                    _palmLeaves = new Material(batch.material) { name = "M_Palm_Leaf", color = Color.white, enableInstancing = true };
                }
                var crown = crowns[variant];
                if (crown == null)
                {
                    crown = crowns[variant] = PalmMesh(variant);
                    _meshes.Add(crown);
                }
                foreach (var tree in batch.props)
                {
                    if (tree == null) continue;
                    if (Mathf.Abs(tree.transform.position.x - 307) < 1f) waterfront.Add(tree);
                    foreach (var part in tree.visibleParts)
                    {
                        if (part == null || part.sharedMaterial != batch.material || !part.TryGetComponent<MeshFilter>(out var filter)) continue;
                        filter.sharedMesh = crown;
                        part.sharedMaterial = _palmLeaves;
                        batch.bounds.Encapsulate(part.bounds);
                    }
                }
                batch.mesh = crown;
                batch.material = _palmLeaves;
            }
        }

        private static Mesh PalmMesh(int variant)
        {
            // Match the tip of the curved trunk in RealisticCityBuilder.Palm.
            var top = new Vector3(Mathf.Sin(1.4f + variant) * .45f, 7.7f + variant * .9f, .08f);
            var rand = new System.Random(1982 + 317 * variant);
            float Range(float lo, float hi) => Mathf.Lerp(lo, hi, (float)rand.NextDouble());
            const int leaves = 21, segments = 23;
            var points = new List<Vector3>(leaves * (segments * 5 + 1));
            var tint = new List<Color32>(points.Capacity);
            var uv = new List<Vector2>(points.Capacity);
            var indices = new List<int>(leaves * segments * 12);
            int Vertex(Vector3 p, Color color, float side, float t)
            {
                points.Add(p);
                tint.Add(color);
                uv.Add(new Vector2(side, t));
                return points.Count - 1;
            }

            // Upright new growth, sweeping middle fronds and a skirt of older,
            // darker leaves. The split tips form an irregular silhouette at speed.
            for (int i = 0; i < leaves; i++)
            {
                float age = i / (leaves - 1f);
                float yaw = i * 137.51f + 33f * variant + Range(-9, 9);
                var along = Quaternion.Euler(0, yaw, 0) * Vector3.forward;
                var across = Vector3.Cross(Vector3.up, along);
                float reach = (1.52f + 2.45f * Mathf.Sin(age * 2.64f)) * Range(.89f, 1.08f);
                float drop = 2.54f - age * 5.7f + Range(-.4f, .35f);
                float arch = Range(.6f, 1.2f);
                float twist = Range(-.35f, .35f);
                float span = Range(.53f, .77f) * Mathf.Lerp(.6f, 1f, Mathf.Clamp01(age * 4f));
                Vector3 Spine(float t) => top + along * (reach * t) + across * (twist * t * t)
                    + Vector3.up * (Mathf.Sin(Mathf.PI * t) * arch + drop * t * t);
                var green = Color.Lerp(new Color(.104f,.195f,.025f), new Color(.018f,.066f,.035f), age);
                if (i > 18) green = Color.Lerp(green, new Color(.102f, .071f, .022f), .58f);
                green *= Range(.76f, 1.1f);
                var start = Vertex(top, green * .34f, .5f, 0f);
                for (int s = 1; s <= segments; s++)
                {
                    float t = s / (float)segments;
                    float mid = (s - .5f) / segments;
                    var p = Spine(t);
                    var stem = green * (.48f + .64f * t);
                    int end = Vertex(p, stem, .5f, t);
                    var tangent = p - points[start];
                    float width = .025f + span * Mathf.Pow(Mathf.Sin(mid * Mathf.PI), .73f);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        // Individual leaflets sweep out and forward. Varying the
                        // slit depth keeps them readable without alpha-cutout cards.
                        float w = width * Range(.79f, 1.07f);
                        var wing = across * (side * w) + Vector3.down * (w * (.55f + side * twist * .78f));
                        var tip = (points[start] + p) * .5f + wing + along * (w * Range(.54f, .81f));
                        float u = .5f + .5f * side;
                        var tipColor = green * Range(.93f, 1.48f) + new Color(.012f, .008f, .002f);
                        float split = Range(.04f, .16f);
                        int a = Vertex(tip - tangent * split, tipColor, u, t);
                        int b = Vertex(tip + tangent * split - wing * Range(.17f, .53f), tipColor * .87f, u, t);
                        indices.Add(start); indices.Add(side > 0 ? end : b); indices.Add(side > 0 ? b : end);
                        indices.Add(start); indices.Add(side > 0 ? b : a); indices.Add(side > 0 ? a : b);
                    }
                    start = end;
                }
            }
            var mesh = new Mesh { name = "Feather palm " + variant };
            mesh.SetVertices(points);
            mesh.SetColors(tint);
            mesh.SetUVs(0, uv);
            mesh.SetTriangles(indices, 0);
            mesh.RecalculateNormals();
            mesh.RecalculateTangents();
            mesh.UploadMeshData(true);
            return mesh;
        }
    }
}
