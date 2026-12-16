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
        else if (!importer.DoesSourceTextureHaveAlpha())
            throw new IOException("Rebuild the model to include the end-grain mask.");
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

    // A shallow, irregular cap. WearNTear drives its height with _SnowLevel.
    static MeshRenderer MakeSnow(Transform parent)
    {
        const int cols = 12, rows = 8;
        var vertices = new Vector3[(cols+1)*(rows+1)];
        var faces = new int[cols*rows*6];
        int next = 0;
        for (int z = 0; z <= rows; z++)
        for (int x = 0; x <= cols; x++)
        {
            int i = z*(cols+1)+x;
            float u = 2f*x/cols-1, v = 2f*z/rows-1;
            float height = Mathf.Min(1, 4*(1-u*u), 3*(1-v*v));
            vertices[i] = new Vector3(.78f*u*(1-.045f*v*v),
                height*(.108f+.051f*Mathf.PerlinNoise(x*.55f, z*.55f)), .48f*v*(1-.07f*u*u));
            if (x == cols || z == rows) continue;
            int j = i+cols+1;
            faces[next++] = i; faces[next++] = j; faces[next++] = i+1;
            faces[next++] = j; faces[next++] = j+1; faces[next++] = i+1;
        }
        var mesh = new Mesh { name = "Snow", vertices = vertices, triangles = faces };
        mesh.RecalculateNormals();
        mesh.RecalculateBounds();
        AssetDatabase.CreateAsset(mesh, Folder+"Snow.asset");
        var shader = AssetDatabase.LoadAssetAtPath<Shader>(Folder+"Snow.shader");
        if (!shader || ShaderUtil.ShaderHasError(shader)) throw new IOException("Missing snow shader");
        var material = new Material(shader);
        AssetDatabase.CreateAsset(material, Folder+"Snow.mat");
        var cap = new GameObject("Snow");
        cap.SetActive(false);
        cap.transform.SetParent(parent, false);
        cap.transform.localPosition = Vector3.up*.762f;
        cap.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = cap.AddComponent<MeshRenderer>();
        renderer.sharedMaterial = material;
        return renderer;
    }

    static GameObject MakePiece(out GameObject body)
    {
        var root = new GameObject("FLG_FeedBarrel") { layer = 10 };
        var view = root.AddComponent<ZNetView>();
        view.m_persistent = true;
        view.m_type = ZDO.ObjectType.Solid;
        var container = root.AddComponent<Container>();
        container.m_name = "$flg_feed_barrel";
        container.m_width = 6;
        container.m_height = 2;
        container.m_privacy = Container.PrivacySetting.Public;
        container.m_checkGuardStone = true;

        var piece = root.AddComponent<Piece>();
        piece.m_name = container.m_name;
        piece.m_description = "$flg_feed_barrel_description";
        piece.m_category = Piece.PieceCategory.Misc;
        piece.m_usage = Piece.UsageTagFlags.Misc | Piece.UsageTagFlags.Storage | Piece.UsageTagFlags.Food;
        piece.m_primaryTarget = piece.m_randomTarget = piece.m_targetNonPlayerBuilt = true;
        piece.m_noInWater = piece.m_notOnTiltingSurface = piece.m_noClipping = true;
        piece.m_canRotate = piece.m_canBeRemoved = true;
        // The runtime enables construction after resolving the configured recipe.
        piece.m_enabled = false;
        body = new GameObject("New") { layer = 10 };
        body.transform.SetParent(root.transform, false);
        var box = body.AddComponent<BoxCollider>();
        box.center = new Vector3(0, .414f, 0);
        box.size = new Vector3(1.754f, .828f, 1.076f);

        var wear = root.AddComponent<WearNTear>();
        wear.m_new = wear.m_worn = wear.m_broken = body;
        wear.m_snow = MakeSnow(root.transform);
        wear.m_fragmentRoots = new[] { body };
        wear.m_noRoofWear = wear.m_supports = false;
        wear.m_noSupportWear = wear.m_triggerPrivateArea = wear.m_burnable = true;
        wear.m_materialType = WearNTear.MaterialType.Iron;
        wear.m_health = 200;
        const HitData.DamageModifier resist = HitData.DamageModifier.Resistant;
        wear.m_damages = new HitData.DamageModifiers {
            m_blunt = resist, m_slash = resist, m_pierce = resist, m_chop = resist,
            m_pickaxe = resist, m_fire = resist, m_frost = resist,
            m_poison = HitData.DamageModifier.Immune, m_spirit = HitData.DamageModifier.Immune
        };
        return root;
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

        string icon = Texture("ElderIcon", true), plainIcon = Texture("PlainIcon", true);
        var root = MakePiece(out var body);
        root.GetComponent<Piece>().m_icon = AssetDatabase.LoadAssetAtPath<Sprite>(icon);
        const string physics = Folder+"Server/FLG_FeedBarrel.prefab", client = Folder+"FLG_FeedBarrel.prefab";
        if (!AssetDatabase.IsValidFolder(Folder+"Server")) AssetDatabase.CreateFolder("Assets/ElderBarrel", "Server");
        if (!PrefabUtility.SaveAsPrefabAsset(root, physics)) throw new IOException(physics);
        body.AddComponent<MeshFilter>().sharedMesh = mesh;
        body.AddComponent<MeshRenderer>().sharedMaterial = spirit;
        if (!PrefabUtility.SaveAsPrefabAsset(root, client)) throw new IOException(client);
        Object.DestroyImmediate(root);

        var bundle = new AssetBundleBuild {
            assetBundleName = "flg_elder_barrel",
            assetNames = new[] { client, physics, Folder+"Wood.mat", icon, plainIcon },
            addressableNames = new[] { "flg_feedbarrel", "flg_feedbarrel_server", "wood", "icon", "plainIcon" }
        };
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("ElderOutput");
        if (!BuildPipeline.BuildAssetBundles("ElderOutput", new[] { bundle },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode,
            target) || ShaderUtil.ShaderHasError(shader)) throw new IOException("Elder Barrel bundle failed");
        var test = AssetBundle.LoadFromFile(Path.GetFullPath("ElderOutput/flg_elder_barrel"));
        if (!test) throw new IOException("Missing bundle");
        try
        {
            foreach (var name in new[] { "flg_feedbarrel", "flg_feedbarrel_server" })
            {
                var go = test.LoadAsset<GameObject>(name);
                var wear = go.GetComponent<WearNTear>();
                if (!go.GetComponent<ZNetView>().m_persistent || !go.GetComponent<Container>().m_checkGuardStone ||
                    !go.GetComponent<Piece>().m_icon || !wear.m_new.GetComponent<BoxCollider>() || !wear.m_snow ||
                    (bool)wear.m_new.GetComponent<MeshRenderer>() != (name == "flg_feedbarrel"))
                    throw new InvalidDataException(name);
            }
            Debug.Log("Verified standalone Feed Barrel prefabs");
        }
        finally { test.Unload(true); }
    }
}
