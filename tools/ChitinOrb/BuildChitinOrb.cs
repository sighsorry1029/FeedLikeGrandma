// Isolated editor project. Only our meshes, artwork and shaders are shipped.
using System;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class BuildChitinOrb
{
    static Mesh ExtractMesh(GameObject model, string name, float diameter)
    {
        var filter = model.transform.Find(name).GetComponent<MeshFilter>();
        var mesh = Object.Instantiate(filter.sharedMesh);
        mesh.name = name;
        var points = mesh.vertices;
        var matrix = filter.transform.localToWorldMatrix;
        for (int i = 0; i < points.Length; i++)
            points[i] = matrix.MultiplyPoint3x4(points[i]);
        mesh.vertices = points;
        var normals = mesh.normals;
        for (int i = 0; i < normals.Length; i++)
            normals[i] = matrix.MultiplyVector(normals[i]).normalized;
        mesh.normals = normals;
        mesh.RecalculateTangents();
        mesh.RecalculateBounds();
        var size = mesh.bounds.size;
        Debug.Log($"{name} size={size:F3}, triangles={mesh.triangles.Length/3}");
        if (Math.Abs(size.x - diameter) > .002f || Math.Abs(size.y - diameter) > .002f ||
            mesh.vertexCount == 0 || mesh.uv.Length != mesh.vertexCount)
            throw new InvalidDataException(name);
        string path = "Assets/" + name + ".asset";
        AssetDatabase.CreateAsset(mesh, path);
        return mesh;
    }

    static string Texture(string name)
    {
        bool icon = name == "Icon";
        string path = "Assets/" + name + ".png";
        var importer = (TextureImporter)AssetImporter.GetAtPath(path);
        if (icon)
        {
            importer.textureType = TextureImporterType.Sprite;
            importer.spriteImportMode = SpriteImportMode.Single;
        }
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.filterMode = icon || name == "Flow" ? FilterMode.Bilinear : FilterMode.Point;
        importer.sRGBTexture = name != "Flow";
        importer.mipmapEnabled = !icon;
        importer.isReadable = icon;
        importer.alphaIsTransparency = icon;
        importer.wrapMode = icon ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
        importer.SaveAndReimport();
        return path;
    }

    static Material SaveMaterial(string name, Shader shader, Texture2D diffuse, Texture2D flow = null, bool filled = false)
    {
        var material = new Material(shader) { name = name, mainTexture = diffuse };
        if (flow)
        {
            material.SetTexture("_FlowMap", flow);
            material.SetFloat("_Filled", filled ? 1 : 0);
        }
        string path = "Assets/" + name + ".mat";
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    // Only native Unity assets go into the bundle. The installed game supplies
    // the behaviour types, so a change to its serialized fields cannot invalidate it.
    static string[] BuildPrefabs(Mesh globe, Mesh ring, Material gel, Material shell)
    {
        const int itemLayer = 12;
        const float outerScale = 1.11f;
        const string server = "Assets/OrbBody.prefab", client = "Assets/FLG_TamingOrb.prefab";
        var root = new GameObject("FLG_TamingOrb") { layer = itemLayer };
        Transform Child(string name, Transform parent)
        {
            var obj = new GameObject(name) { layer = itemLayer };
            obj.transform.SetParent(parent, false);
            return obj.transform;
        }

        var body = root.AddComponent<Rigidbody>();
        body.mass = 1;
        body.angularDamping = .1f;
        body.constraints = RigidbodyConstraints.FreezeRotation;
        body.collisionDetectionMode = CollisionDetectionMode.Continuous;
        // Keep physics outside the stand visual and the animated pivot.
        var anchor = Child("Physics", root.transform);
        anchor.localPosition = Vector3.up * .30f;
        anchor.gameObject.AddComponent<SphereCollider>().radius = .35f;
        var attach = Child("attach", root.transform);
        attach.localPosition = Vector3.down * .06f;
        var pivot = Child("model", attach);
        pivot.localPosition = Vector3.up * .60f;
        if (!PrefabUtility.SaveAsPrefabAsset(root, server)) throw new IOException(server);

        MeshRenderer Part(string name, Mesh mesh, Material material)
        {
            var obj = Child(name, pivot).gameObject;
            obj.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = obj.AddComponent<MeshRenderer>();
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            renderer.receiveShadows = false;
            return renderer;
        }
        var core = Part("Core", globe, gel);
        var inner = Part("InnerRing", ring, shell);
        var outer = Part("OuterRing", ring, shell);
        outer.transform.localScale = Vector3.one * outerScale;
        inner.transform.localRotation = Quaternion.AngleAxis(39, Vector3.forward) * Quaternion.AngleAxis(76, Vector3.right);
        outer.transform.localRotation = Quaternion.AngleAxis(-39, Vector3.forward) * Quaternion.AngleAxis(81, Vector3.right);
        var contents = Part("Contents", globe, gel);
        contents.enabled = false;
        var lod = root.AddComponent<LODGroup>();
        lod.SetLODs(new[] { new LOD(.08253103f, new Renderer[] { core, inner, outer, contents }) });
        lod.localReferencePoint = pivot.position;
        lod.size = ring.bounds.size.x * outerScale;
        if (!PrefabUtility.SaveAsPrefabAsset(root, client)) throw new IOException(client);
        Object.DestroyImmediate(root);
        return new[] { client, server };
    }

    public static void Run()
    {
        const BuildTarget target = BuildTarget.StandaloneWindows64;
        PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
        PlayerSettings.SetGraphicsAPIs(target, new[] {
            GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLCore });
        Shader LoadShader(string name)
        {
            string path = "Assets/" + name + ".shader";
            var shader = AssetDatabase.LoadAssetAtPath<Shader>(path);
            if (!shader || ShaderUtil.ShaderHasError(shader)) throw new InvalidDataException(path);
            return shader;
        }
        var gel = LoadShader("OrbGel");
        var chitin = LoadShader("OrbChitin");
        var spirit = LoadShader("OrbSpirit");
        var color = AssetDatabase.LoadAssetAtPath<Texture2D>(Texture("SeaGlass"));
        var flow = AssetDatabase.LoadAssetAtPath<Texture2D>(Texture("Flow"));
        var plates = AssetDatabase.LoadAssetAtPath<Texture2D>(Texture("Chitin"));
        if (!color || !flow || !plates) throw new InvalidDataException("Missing orb textures");
        var model = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Orb.fbx");
        var prefabs = BuildPrefabs(ExtractMesh(model, "Core", .8652f), ExtractMesh(model, "Ring", 1.015f),
            SaveMaterial("OrbEmpty", gel, color, flow), SaveMaterial("OrbChitin", chitin, plates));
        var filled = SaveMaterial("OrbFilled", gel, color, flow, true);
        var portrait = SaveMaterial("OrbSpirit", spirit, null);
        string icon = Texture("Icon");
        if (!AssetDatabase.LoadAssetAtPath<Sprite>(icon)) throw new InvalidDataException(icon);
        var bundle = new AssetBundleBuild {
            assetBundleName = "flg_chitin_orb",
            assetNames = new[] { prefabs[0], prefabs[1], icon,
                AssetDatabase.GetAssetPath(filled), AssetDatabase.GetAssetPath(portrait) },
            addressableNames = new[] { "orb", "body", "icon", "filled", "spirit" }
        };
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Output");
        if (!BuildPipeline.BuildAssetBundles("Output", new[] { bundle },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
            target)) throw new IOException("Chitin orb bundle failed");
    }
}
