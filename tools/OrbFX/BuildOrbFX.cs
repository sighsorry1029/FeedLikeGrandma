// Runs in an isolated Unity editor project. No script components go into the bundle.
using System;
using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using Object = UnityEngine.Object;

public static class BuildOrbFX
{
    private static readonly Color Jade = new(.22f, .97f, .53f);
    private static readonly Color Mint = new(.74f, 1f, .79f);
    private static readonly Color Amber = new(1f, .81f, .39f);
    private static Material seal, spark, glow, smoke;

    public static void Run()
    {
        seal = TextureMaterial("Seal", 192, false, DrawSeal);
        spark = TextureMaterial("Shard", 16, true, (x, y) =>
            Mathf.Abs(x + .12f * y) * 1.7f + Mathf.Abs(y) < .96f ? 1f : 0f);
        glow = TextureMaterial("Bloom", 64, false, (x, y) =>
            Mathf.Pow(Mathf.Max(0f, 1f - Mathf.Sqrt(x * x + y * y)), 2.6f));
        smoke = TextureMaterial("Wisp", 64, false, (x, y) =>
            Mathf.Clamp01(1 - x * x - y * y) * Mathf.PerlinNoise(5 + x * 3, 4 + y * 3) *
            Mathf.PerlinNoise(1 + y * 6, 2 + x * 6));

        var paths = new List<string>();
        var names = new List<string>();
        foreach (string action in new[] { "capture", "release" })
        {
            var root = new GameObject(action);
            if (action == "capture") Capture(root);
            else Release(root);
            var audio = root.AddComponent<AudioSource>();
            audio.playOnAwake = false;
            audio.spatialBlend = 1;
            audio.dopplerLevel = 0;
            audio.minDistance = 3.5f;
            audio.maxDistance = 28f;
            audio.rolloffMode = AudioRolloffMode.Linear;
            string prefab = "Assets/" + action + ".prefab";
            if (!PrefabUtility.SaveAsPrefabAsset(root, prefab)) throw new IOException(prefab);
            Object.DestroyImmediate(root);
            paths.Add(prefab);
            names.Add(action);
            for (int i = 0; i < 3; i++)
            {
                string clip = $"Assets/{action}{i}.wav";
                var importer = (AudioImporter)AssetImporter.GetAtPath(clip);
                var settings = importer.defaultSampleSettings;
                settings.loadType = AudioClipLoadType.DecompressOnLoad;
                settings.preloadAudioData = true;
                settings.compressionFormat = AudioCompressionFormat.Vorbis;
                settings.quality = .83f;
                importer.defaultSampleSettings = settings;
                importer.SaveAndReimport();
                var sound = AssetDatabase.LoadAssetAtPath<AudioClip>(clip);
                if (!sound || sound.channels != 1 || sound.length is < 1 or > 1.8f)
                    throw new InvalidDataException(clip);
                paths.Add(clip);
                names.Add(action + i);
            }
        }
        const BuildTarget target = BuildTarget.StandaloneWindows64;
        PlayerSettings.SetUseDefaultGraphicsAPIs(target, false);
        PlayerSettings.SetGraphicsAPIs(target, new[] {
            GraphicsDeviceType.Direct3D11, GraphicsDeviceType.Vulkan, GraphicsDeviceType.OpenGLCore });
        AssetDatabase.SaveAssets();
        Directory.CreateDirectory("Output");
        var bundle = new AssetBundleBuild {
            assetBundleName = "flg_orb_fx", assetNames = paths.ToArray(), addressableNames = names.ToArray()
        };
        if (!BuildPipeline.BuildAssetBundles("Output", new[] { bundle },
            BuildAssetBundleOptions.ChunkBasedCompression | BuildAssetBundleOptions.StrictMode, target))
            throw new IOException("Orb effects could not be bundled.");
    }

    private static Material TextureMaterial(string name, int size, bool pixel, Func<float, float, float> alpha)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) {
            filterMode = pixel ? FilterMode.Point : FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp
        };
        for (int y = 0; y < size; y++)
        for (int x = 0; x < size; x++)
        {
            float a = alpha((x + .5f) * 2 / size - 1, (y + .5f) * 2 / size - 1);
            tex.SetPixel(x, y, new Color(1, 1, 1, a));
        }
        tex.Apply();
        AssetDatabase.CreateAsset(tex, $"Assets/{name}.asset");
        var mat = new Material(Shader.Find("Sprites/Default")) { mainTexture = tex };
        AssetDatabase.CreateAsset(mat, $"Assets/{name}.mat");
        return mat;
    }

    // A broken, notched band with eight angular bind marks. Leave the centre clear.
    private static float DrawSeal(float x, float y)
    {
        float r = Mathf.Sqrt(x * x + y * y);
        float a = Mathf.Atan2(y, x);
        float u = Mathf.Abs(Mathf.Repeat(a + Mathf.PI / 8, Mathf.PI / 4) - Mathf.PI / 8);
        if (u < .027f && r > .67f && r < .99f) return 1;
        if (u < .116f && Mathf.Abs(Mathf.Abs(r - .83f) + u * 1.22f - .132f) < .025f) return 1;
        if (u > .15f && u < .36f && Mathf.Abs(r - .88f) < .023f) return .95f;
        if (u > .1f && Mathf.Abs(r - .78f) < .016f) return .82f;
        if (u > .33f && Mathf.Abs(r - .68f) < .02f) return .9f;
        return .22f * Mathf.Clamp01(1 - Mathf.Abs(r - .84f) / .16f);
    }

    private static void Capture(GameObject root)
    {
        Ring(root, "Inward seal", Jade, 0, .39f, 2.9f, true, -.3f);
        Burst(root, "Draw", spark, Mint, 42, 0, .36f, .145f, 1.34f, -3.65f, .4f);
        Burst(root, "Spirits", glow, Jade, 12, 0, .37f, .69f, 1.19f, -3.2f);
        Burst(root, "Embers", spark, Amber, 13, .045f, .3f, .065f, 1.12f, -3.6f, -.28f);
        Burst(root, "Breath", smoke, new Color(.05f,.55f,.37f,.58f), 14, 0, .48f, .89f, 1, -2.1f, .15f);
        Burst(root, "Seal flash", glow, Mint, 1, 0, .27f, 1.82f, 0, 0);
        Burst(root, "Afterglow", spark, Jade, 11, .35f, .69f, .062f, .08f, .49f, .62f);
    }

    private static void Release(GameObject root)
    {
        Ring(root, "Opening seal", Mint, 0, .54f, 3.24f, false, -.34f);
        Ring(root, "Echo", Jade, .08f, .57f, 2.52f, false, -.22f);
        Burst(root, "Pulse", glow, Mint, 1, 0, .34f, 2.2f, 0, 0);
        Burst(root, "Splinters", spark, Jade, 33, 0, .55f, .163f, .13f, 2.6f, .56f);
        Burst(root, "Spirits", glow, Jade, 12, .035f, .52f, .64f, .14f, 2.14f, .47f);
        Burst(root, "Gold flecks", spark, Amber, 16, .03f, .67f, .086f, .17f, 1.7f, .92f);
        Burst(root, "Veil", smoke, new Color(.08f,.52f,.38f,.6f), 16, .02f, .76f, 1.04f, .18f, 1.23f, .4f);
        Burst(root, "Lift", spark, Mint, 12, .13f, 1.12f, .052f, .62f, .31f, .87f);
    }

    private static void Ring(GameObject root, string name, Color color, float delay, float life,
        float diameter, bool inward, float y)
    {
        var ps = Burst(root, name, seal, color, 1, delay, life, diameter, 0, 0);
        ps.transform.localPosition = Vector3.up * y;
        ps.GetComponent<ParticleSystemRenderer>().renderMode = ParticleSystemRenderMode.HorizontalBillboard;
        var size = ps.sizeOverLifetime;
        size.size = new ParticleSystem.MinMaxCurve(1, inward
            ? new AnimationCurve(new Keyframe(0, 1), new Keyframe(.62f, .66f, -1.1f, -1.1f), new Keyframe(1, .075f))
            : new AnimationCurve(new Keyframe(0, .1f, 2.6f, 2.6f), new Keyframe(1, 1)));
        var spin = ps.rotationOverLifetime;
        spin.enabled = true;
        spin.z = inward ? -1.35f : .82f;
    }

    private static ParticleSystem Burst(GameObject root, string name, Material material, Color tint,
        short count, float delay, float lifetime, float diameter, float radius, float speed, float lift = 0)
    {
        var layer = new GameObject(name);
        layer.transform.SetParent(root.transform, false);
        var ps = layer.AddComponent<ParticleSystem>();
        ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
        var main = ps.main;
        main.loop = false;
        main.duration = .1f;
        main.startDelay = delay;
        main.startLifetime = lifetime;
        main.startSpeed = speed;
        main.startColor = tint;
        main.startSize = new ParticleSystem.MinMaxCurve(count == 1 ? diameter : diameter * .46f, diameter);
        main.startRotation = new ParticleSystem.MinMaxCurve(0, Mathf.PI * 2);
        main.maxParticles = count;
        main.scalingMode = ParticleSystemScalingMode.Hierarchy;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        var emission = ps.emission;
        emission.rateOverTime = 0;
        emission.SetBursts(new[] { new ParticleSystem.Burst(0, count) });
        var shape = ps.shape;
        shape.enabled = radius > 0;
        if (shape.enabled)
        {
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = radius;
            shape.radiusThickness = speed < 0 ? .05f : .55f;
        }
        if (lift != 0)
        {
            var velocity = ps.velocityOverLifetime;
            velocity.enabled = true;
            velocity.y = lift;
        }
        var size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(1, AnimationCurve.EaseInOut(0, 1, 1, .16f));
        var fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        float onset = delay == 0 && material != smoke ? 1f : 0f;
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0), new GradientColorKey(Color.white, 1) },
            new[] { new GradientAlphaKey(onset, 0), new GradientAlphaKey(1, material == smoke ? .22f : .06f),
                new GradientAlphaKey(.86f, .51f), new GradientAlphaKey(0, 1) });
        fade.color = gradient;
        var renderer = layer.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.maxParticleSize = .88f;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        return ps;
    }
}
