using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class BuildElderBarrel
{
    const string Folder = "Assets/ElderBarrel/";

    static string Texture(string name, bool icon)
    {
        string path = Folder + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (icon)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
        }
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = icon ? FilterMode.Bilinear : FilterMode.Point;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.mipmapEnabled = !icon;
        importer.alphaIsTransparency = icon;
        importer.isReadable = icon;
        importer.SaveAndReimport();
        if (icon && !AssetDatabase.LoadAssetAtPath<Sprite>(path)) throw new IOException(path);
        return path;
    }

    public static void Run()
    {
        const BuildTarget target = BuildTarget.StandaloneWindows64;
        PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
        PlayerSettings.SetGraphicsAPIs(target, new[] {
            GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLCore });
        var model = AssetDatabase.LoadAssetAtPath<GameObject>(Folder + "ElderBarrel.fbx");
        var filter = model.GetComponentInChildren<MeshFilter>();
        var mesh = Object.Instantiate(filter.sharedMesh);
        var matrix = filter.transform.localToWorldMatrix;
        var points = mesh.vertices;
        var normals = mesh.normals;
        for (int i = 0; i < points.Length; i++)
        {
            points[i] = matrix.MultiplyPoint3x4(points[i]);
            normals[i] = matrix.MultiplyVector(normals[i]).normalized;
        }
        mesh.vertices = points;
        mesh.normals = normals;
        mesh.name = "ElderBarrel";
        mesh.RecalculateBounds();
        mesh.RecalculateTangents();
        var size = mesh.bounds.size;
        Debug.Log($"ElderBarrel size={size:F3} bottom={mesh.bounds.min.y:F3} triangles={mesh.triangles.Length/3}");
        if (Math.Abs(size.x - 1.82f) > .04f || Math.Abs(mesh.bounds.max.y - .83f) > .01f ||
            Math.Abs(mesh.bounds.min.y) > .01f || Math.Abs(size.z - 1.22f) > .025f ||
            mesh.uv.Length != mesh.vertexCount || mesh.subMeshCount != 1) throw new InvalidDataException("Unexpected geometry");
        AssetDatabase.CreateAsset(mesh, Folder + "Trough.asset");
        var atlas = AssetDatabase.LoadAssetAtPath<Texture2D>(Texture("Elder", false));
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder + "Elder.shader");
        if (!atlas || !shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException("Elder shader or texture");
        var spirit = new Material(shader) { mainTexture = atlas };
        AssetDatabase.CreateAsset(spirit, Folder + "Spirit.mat");
        var wood = new Material(spirit);
        wood.SetFloat("_Spirit", 0);
        AssetDatabase.CreateAsset(wood, Folder + "Wood.mat");

        // Layer 10 is the game's piece layer. Physics is identical for all roles.
        var body = new GameObject("Barrel") { layer = 10 };
        var box = body.AddComponent<BoxCollider>();
        box.center = new Vector3(0, .414f, 0);
        box.size = new Vector3(1.754f, .828f, 1.076f);
        string physics = Folder + "Body.prefab", client = Folder + "Trough.prefab";
        if (!PrefabUtility.SaveAsPrefabAsset(body, physics)) throw new IOException(physics);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        body.AddComponent<MeshRenderer>().sharedMaterial = spirit;
        if (!PrefabUtility.SaveAsPrefabAsset(body, client)) throw new IOException(client);
        Object.DestroyImmediate(body);

        var bundle = new AssetBundleBuild {
            assetBundleName = "flg_elder_barrel",
            assetNames = new[] { client, physics, Folder+"Wood.mat", Texture("ElderIcon", true), Texture("PlainIcon", true) },
            addressableNames = new[] { "trough", "body", "wood", "icon", "plainIcon" }
        };
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("ElderOutput");
        if (!BuildPipeline.BuildAssetBundles("ElderOutput", new[] { bundle },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
            target) || ShaderUtil.ShaderHasError(shader)) throw new IOException("Elder Barrel bundle failed");
    }
}
