using System;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using BepInEx.Bootstrap;
using UnityEngine;

namespace FeedLikeGrandma;

// Only consulted on a memory miss. Include the loaded plugin set when a prefab
// has no reliable owner. GUIDs and module IDs are independent of install paths.
internal static class RenderIconCache
{
    private static string? _plugins;
    private static string? _lastRoot;

    internal static string Key(GameObject prefab, string id, string framing, string owner = "")
    {
        using var bytes = new MemoryStream();
        using var data = new BinaryWriter(bytes);
        data.Write(global::Version.GetVersionString());
        data.Write((int)QualitySettings.activeColorSpace);
        data.Write(id);
        data.Write(framing);
        data.Write(owner);
        if (owner.Length != 0 && Chainloader.PluginInfos.TryGetValue(owner, out var source) && source.Instance != null)
        {
            data.Write(source.Metadata.Version.ToString());
            data.Write(source.Instance.GetType().Module.ModuleVersionId.ToByteArray());
        }
        else
        {
            _plugins ??= string.Join("\n", Chainloader.PluginInfos.OrderBy(p => p.Key, StringComparer.Ordinal)
                .Select(p => p.Key + ":" + p.Value.Metadata.Version + ":" +
                    (p.Value.Instance == null ? "?" : p.Value.Instance.GetType().Module.ModuleVersionId.ToString("N"))));
            data.Write(_plugins);
        }

        // Shared assets only. Never instantiate materials or read back GPU data.
        foreach (var renderer in prefab.GetComponentsInChildren<Renderer>(true))
        {
            if (renderer is not (MeshRenderer or SkinnedMeshRenderer)) continue;
            data.Write(renderer.name);
            data.Write(renderer.enabled);
            for (var t = renderer.transform; t != null; t = t.parent)
            {
                data.Write(t.gameObject.activeSelf);
                Vector(t.localScale);
                if (t == prefab.transform) break;
                Vector(t.localPosition);
                var q = t.localRotation;
                data.Write(q.x); data.Write(q.y); data.Write(q.z); data.Write(q.w);
            }
            var mesh = renderer is SkinnedMeshRenderer skin ? skin.sharedMesh : renderer.GetComponent<MeshFilter>()?.sharedMesh;
            data.Write(mesh != null);
            if (mesh != null)
            {
                data.Write(mesh.name);
                data.Write(mesh.vertexCount);
                data.Write(mesh.subMeshCount);
                Vector(mesh.bounds.center);
                Vector(mesh.bounds.size);
            }
            foreach (var material in renderer.sharedMaterials)
            {
                data.Write(material != null);
                if (material == null) continue;
                data.Write(material.name);
                data.Write(material.shader == null ? "" : material.shader.name);
                if (material.HasProperty("_Color"))
                {
                    var color = material.GetColor("_Color");
                    data.Write(color.r); data.Write(color.g); data.Write(color.b); data.Write(color.a);
                }
                var texture = material.HasProperty("_MainTex") ? material.GetTexture("_MainTex") : null;
                if (texture == null) continue;
                data.Write(texture.name);
                data.Write(texture.width);
                data.Write(texture.height);
            }
        }
        using var sha = SHA256.Create();
        bytes.Position = 0;
        return BitConverter.ToString(sha.ComputeHash(bytes)).Replace("-", "");

        void Vector(Vector3 v) { data.Write(v.x); data.Write(v.y); data.Write(v.z); }
    }

    internal static void Touch(string path)
    {
        try
        {
            var now = DateTime.UtcNow;
            if (File.GetLastWriteTimeUtc(path) < now.AddDays(-1) &&
                (File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0)
                File.SetLastWriteTimeUtc(path, now);
        }
        catch (Exception) { } // A read-only cache hit is still usable.
    }

    internal static string DirectoryPath()
    {
        string save = Utils.GetSaveDataPath(FileHelpers.FileSource.Local);
        if (string.IsNullOrWhiteSpace(save)) throw new IOException("Local save directory unavailable");
        string root = Path.Combine(save, "FeedLikeGrandma");
        if (_lastRoot != root)
        {
            _lastRoot = root;
            _ = Task.Run(() =>
            {
                Prune(root, @"\A[0-9a-fA-F]{64}\.flgicon\z", "cache", "v1", "icons");
            });
        }
        return Path.Combine(root, "cache", "v1", "icons");
    }

    private static void Prune(string root, string pattern, params string[] parts)
    {
        try
        {
            string dir = root;
            if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return;
            foreach (string part in parts)
            {
                dir = Path.Combine(dir, part);
                if ((File.GetAttributes(dir) & FileAttributes.ReparsePoint) != 0) return;
            }
            var now = DateTime.UtcNow;
            foreach (string path in Directory.EnumerateFiles(dir))
            {
                try
                {
                    string name = Path.GetFileName(path);
                    bool temp = Regex.IsMatch(name, @"\A[0-9a-fA-F]{32}\.tmp\z");
                    if (!temp && !Regex.IsMatch(name, pattern)) continue;
                    if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) == 0 &&
                        File.GetLastWriteTimeUtc(path) < now.AddDays(temp ? -1 : -90))
                        File.Delete(path);
                }
                catch (Exception) { } // Another process may still be writing or using it.
            }
        }
        catch (Exception) { } // Missing or inaccessible directories must not block rendering.
    }
}
