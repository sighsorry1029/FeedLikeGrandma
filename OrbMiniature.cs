using System;
using System.Collections.Generic;
using UnityEngine;
using Object = UnityEngine.Object;

namespace FeedLikeGrandma;

// One static mesh per creature prefab per session, including all visible body parts.
// Only the baked geometry is ours. Materials and their textures belong to the game.
internal sealed class OrbMiniature
{
    private static readonly Dictionary<GameObject, OrbMiniature?> Cache = new();
    internal readonly Mesh Mesh;
    internal readonly Material[] Materials;

    private OrbMiniature(Mesh mesh, Material[] materials)
    {
        Mesh = mesh;
        Materials = materials;
    }

    internal static OrbMiniature? Get(GameObject prefab)
    {
        if (Cache.TryGetValue(prefab, out var cached)) return cached;
        OrbMiniature? model = null;
        try
        {
            model = Build(prefab);
        }
        catch (Exception ex)
        {
            FeedLikeGrandmaPlugin.Log.LogDebug($"Could not bake {prefab.name} for the orb: {ex.Message}");
        }
        // A failed bake must not poison the separate portrait cache.
        Cache[prefab] = model;
        return model;
    }

    internal static void Clear()
    {
        foreach (var model in Cache.Values)
            if (model != null && model.Mesh) Object.Destroy(model.Mesh);
        Cache.Clear();
    }

    private static bool Visible(Renderer renderer, Transform root)
    {
        if (!renderer || !renderer.enabled || renderer is not (MeshRenderer or SkinnedMeshRenderer)) return false;
        for (var t = renderer.transform; t != root; t = t.parent)
            if (!t || !t.gameObject.activeSelf) return false;
        return true;
    }

    private static HashSet<Renderer> SelectParts(GameObject prefab)
    {
        Transform root = prefab.transform;
        var parts = new HashSet<Renderer>();
        foreach (Renderer r in prefab.GetComponentsInChildren<Renderer>(true))
            if (Visible(r, root)) parts.Add(r);

        // Some vanilla groups have empty slots (Hen), and attachments can be
        // outside a group. Only replace renderers actually managed by that group.
        foreach (LODGroup group in prefab.GetComponentsInChildren<LODGroup>(true))
        {
            if (!group.enabled || group.lodCount < 2) continue;
            var levels = group.GetLODs();
            Renderer[]? selected = null;
            foreach (LOD level in levels)
            {
                foreach (Renderer r in level.renderers)
                {
                    if (!r) continue;
                    parts.Remove(r);
                    if (Visible(r, root)) selected = level.renderers;
                }
            }
            if (selected != null)
                foreach (Renderer r in selected)
                    if (Visible(r, root)) parts.Add(r);
        }
        return parts;
    }

    private static OrbMiniature? Build(GameObject prefab)
    {
        var parts = SelectParts(prefab);
        if (parts.Count == 0) return null;
        var inputs = new List<CombineInstance>();
        var materials = new List<Material>();
        var temporary = new List<Mesh>();
        Mesh? combined = null;
        try
        {
            int vertices = 0;
            Matrix4x4 toRoot = prefab.transform.worldToLocalMatrix;
            foreach (var renderer in parts)
            {
                var skin = renderer as SkinnedMeshRenderer;
                Mesh? mesh = skin ? skin!.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
                if (!mesh || mesh!.vertexCount == 0 || mesh.subMeshCount == 0) return null;
                // CombineMeshes can duplicate vertices per submesh. Bound the work
                // before baking unusually expensive modded models for a small prop.
                if (inputs.Count + mesh.subMeshCount > 8 ||
                    mesh.vertexCount > (32768 - vertices) / mesh.subMeshCount) return null;
                vertices += mesh.vertexCount * mesh.subMeshCount;
                if (skin)
                {
                    mesh = new Mesh();
                    temporary.Add(mesh);
                    // Bake in renderer-local space. Apply the full transform once,
                    // including the distinct import scales of the skin and its bones.
                    skin!.BakeMesh(mesh, true);
                }
                if (!mesh.isReadable || mesh.vertexCount == 0 || mesh.subMeshCount == 0) return null;
                Material[] slots = renderer.sharedMaterials;
                if (slots.Length < mesh.subMeshCount) return null;
                Matrix4x4 matrix = toRoot * renderer.transform.localToWorldMatrix;
                for (int i = 0; i < mesh.subMeshCount; i++)
                {
                    var material = slots[i];
                    if (!material || !material.shader || !material.shader.isSupported ||
                        material.renderQueue > 2500 || mesh.GetTopology(i) != MeshTopology.Triangles) return null;
                    materials.Add(material);
                    inputs.Add(new CombineInstance { mesh = mesh, subMeshIndex = i, transform = matrix });
                }
            }

            bool singleMaterial = materials.TrueForAll(m => m == materials[0]);
            combined = new Mesh { name = "FLG Miniature " + prefab.name };
            combined.CombineMeshes(inputs.ToArray(), singleMaterial, true);
            if (combined.vertexCount == 0 || combined.subMeshCount != (singleMaterial ? 1 : materials.Count))
                return null;

            // Normalize the actual silhouette, including tails and horns, to a
            // unit sphere. Renderer bounds often include the full animation range.
            Vector3[] points = combined.vertices;
            combined.RecalculateBounds();
            Vector3 center = combined.bounds.center;
            float radiusSquared = 0;
            for (int i = 0; i < points.Length; i++)
            {
                points[i] -= center;
                float distance = points[i].sqrMagnitude;
                if (float.IsNaN(distance) || float.IsInfinity(distance)) return null;
                radiusSquared = Mathf.Max(radiusSquared, distance);
            }
            if (radiusSquared <= 0f) return null;
            float scale = 1f / Mathf.Sqrt(radiusSquared);
            for (int i = 0; i < points.Length; i++) points[i] *= scale;
            combined.vertices = points;
            combined.RecalculateBounds();
            combined.UploadMeshData(true);
            var model = new OrbMiniature(combined, singleMaterial ? new[] { materials[0] } : materials.ToArray());
            combined = null;
            return model;
        }
        finally
        {
            foreach (var mesh in temporary) Object.Destroy(mesh);
            if (combined) Object.Destroy(combined);
        }
    }
}
