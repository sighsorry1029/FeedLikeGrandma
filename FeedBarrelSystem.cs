using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEngine.Rendering;

namespace FeedLikeGrandma;

internal static class FeedBarrelSystem
{
    internal const string PrefabName = "FLG_FeedBarrel";
    internal const float BedHeight = .768f;
    private const string SourcePrefabName = "piece_chest_barrel";
    private const int DefaultColumns = 6;
    private const int DefaultRows = 2;
    private const int MinColumns = 6;
    private const int MaxColumns = 8;
    private const int MinRows = 2;
    private const int MaxRows = 100;

    private static GameObject? _prefab;
    private static GameObject? _prefabContainer;
    private static Material? _wood, _spirit;
    private static Sprite? _plainIcon, _spiritIcon;

    internal static void OnGameDataChanged() => FeedBarrelDisplay.ClearTemplates();

    internal static bool IsEnabled => !string.IsNullOrWhiteSpace(FeedLikeGrandmaPlugin.FeedBarrelRecipe.Value);

    internal static void RegisterPrefabsAndPieces(ObjectDB? objectDb = null)
    {
        objectDb ??= ObjectDB.instance;
        GameObject? prefab = RegisterPersistentPrefabCore(objectDb, configureBuildRequirements: true);
        if ((object?)prefab == null)
        {
            return;
        }

        RegisterWithHammer(objectDb, prefab);
    }

    internal static void RegisterPersistentPrefab(ObjectDB? objectDb = null)
    {
        RegisterPersistentPrefabCore(
            objectDb ?? ObjectDB.instance,
            configureBuildRequirements: false);
    }

    private static GameObject? RegisterPersistentPrefabCore(
        ObjectDB? objectDb,
        bool configureBuildRequirements)
    {
        GameObject? prefab = EnsurePrefab();
        if ((object?)prefab == null)
        {
            return null;
        }

        ConfigurePrefab(prefab, objectDb, configureBuildRequirements);
        if ((object?)ZNetScene.instance != null)
        {
            RegisterWithZNetScene(ZNetScene.instance, prefab);
        }

        FeedAutoFeedSystem.RefreshRegisteredContainerSizes();
        return prefab;
    }

    internal static bool IsFeedBarrel(Container? container)
    {
        if (container == null)
        {
            return false;
        }

        return IsFeedBarrel(((Component)container).gameObject);
    }

    internal static bool IsFeedBarrel(GameObject? gameObject)
    {
        if (gameObject == null)
        {
            return false;
        }

        return string.Equals(Utils.GetPrefabName(gameObject), PrefabName, StringComparison.Ordinal);
    }

    private static GameObject? EnsurePrefab()
    {
        if ((object?)_prefab != null)
        {
            return _prefab;
        }

        GameObject? existing = FindScenePrefab(PrefabName);
        if ((object?)existing != null)
        {
            _prefab = existing;
            return _prefab;
        }

        GameObject? source = FindScenePrefab(SourcePrefabName);
        if ((object?)source == null)
        {
            return null;
        }

        GameObject prefab = UnityEngine.Object.Instantiate(source, EnsurePrefabContainer().transform);
        prefab.name = PrefabName;

        if ((object?)prefab.GetComponent<Piece>() == null ||
            (object?)prefab.GetComponent<Container>() == null ||
            (object?)prefab.GetComponent<ZNetView>() == null)
        {
            FeedLikeGrandmaPlugin.Log.LogWarning($"Could not create {PrefabName}: {SourcePrefabName} did not have the expected Piece, Container, and ZNetView components.");
            UnityEngine.Object.Destroy(prefab);
            return null;
        }

        InstallTrough(prefab);
        _prefab = prefab;
        return _prefab;
    }

    private static void ConfigurePrefab(
        GameObject prefab,
        ObjectDB? objectDb,
        bool configureBuildRequirements)
    {
        Piece? piece = prefab.GetComponent<Piece>();
        if ((object?)piece != null)
        {
            bool enabled = IsEnabled;
            piece.m_name = FeedLocalization.FeedBarrelNameToken;
            piece.m_description = FeedLocalization.FeedBarrelDescriptionToken;
            piece.m_enabled = enabled;
            piece.m_category = Piece.PieceCategory.Misc;
            Sprite? icon = UseEctoplasm ? _spiritIcon : _plainIcon;
            if (icon) piece.m_icon = icon;

            if (configureBuildRequirements && (object?)objectDb != null)
            {
                piece.m_resources = enabled
                    ? BuildRequirements(objectDb, FeedLikeGrandmaPlugin.FeedBarrelRecipe.Value).ToArray()
                    : Array.Empty<Piece.Requirement>();
            }
        }

        Container? container = prefab.GetComponent<Container>();
        if ((object?)container != null)
        {
            container.m_name = FeedLocalization.FeedBarrelNameToken;
            ApplyConfiguredContainerSize(container);
        }
    }

    internal static void ApplyConfiguredContainerSize(Container? container)
    {
        if ((object?)container == null || !IsFeedBarrel(container))
        {
            return;
        }

        // This hook also refreshes existing pieces on a live config change.
        Material? material = UseEctoplasm ? _spirit : _wood;
        if (material && container.TryGetComponent(out WearNTear wear) && wear.m_new &&
            wear.m_new.TryGetComponent(out MeshRenderer renderer) && renderer.sharedMaterial != material)
            renderer.sharedMaterial = material;

        GetConfiguredContainerSize(out int columns, out int rows);
        container!.m_width = columns;
        container.m_height = rows;

        Inventory? inventory = container.GetInventory();
        if (inventory == null)
        {
            return;
        }

        inventory.InventoryWidth() = columns;
        inventory.InventoryHeight() = rows;
    }

    private static bool UseEctoplasm =>
        FeedLikeGrandmaPlugin.FeedBarrelMaterialStyle.Value == FeedLikeGrandmaPlugin.FeedBarrelMaterial.Ectoplasm;

    private static void InstallTrough(GameObject prefab)
    {
        AssetBundle? bundle = null;
        try
        {
            // Only replace the inactive clone's shell. Keep its existing ZNetView,
            // Piece, Container, build rules, access checks, sounds and damage policy.
            var wear = prefab.GetComponent<WearNTear>();
            var container = prefab.GetComponent<Container>();
            var collider = prefab.transform.Find("collider");
            if (!wear || !wear.m_new || wear.m_new.transform.parent != prefab.transform ||
                wear.m_new != wear.m_worn || wear.m_new != wear.m_broken ||
                !collider || !collider.GetComponent<Collider>())
                throw new InvalidDataException("Unexpected barrel hierarchy.");

            using Stream stream = typeof(FeedBarrelSystem).Assembly.GetManifestResourceStream("FeedLikeGrandma.ElderBarrel")
                ?? throw new InvalidDataException("Missing trough bundle.");
            using MemoryStream data = new();
            stream.CopyTo(data);
            bundle = AssetBundle.LoadFromMemory(data.ToArray());
            if (!bundle) throw new InvalidDataException("Invalid trough bundle.");
            bool visuals = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
                           !(ZNet.instance && ZNet.instance.IsDedicated());
            var model = bundle!.LoadAsset<GameObject>(visuals ? "trough" : "body");
            if (!model || !model.GetComponent<BoxCollider>())
                throw new InvalidDataException("Missing trough body.");

            var icon = bundle.LoadAsset<Sprite>("icon");
            var plain = bundle.LoadAsset<Sprite>("plainIcon");
            var spirit = visuals ? model.GetComponent<MeshRenderer>()?.sharedMaterial : null;
            var wood = visuals ? bundle.LoadAsset<Material>("wood") : null;
            if (!icon || !plain || (visuals && (!spirit || !wood || !model.GetComponent<MeshFilter>()?.sharedMesh)))
                throw new InvalidDataException("Incomplete trough visuals.");

            var body = UnityEngine.Object.Instantiate(model, prefab.transform, false);
            body.name = "New";
            body.layer = collider.gameObject.layer;
            // WearNTear controls the snow level. Its lid mesh displaces vertices
            // in local Y, so fit both its footprint and its depth to the tray.
            if (wear.m_snow && wear.m_snow.transform.parent == prefab.transform)
            {
                var snow = wear.m_snow.transform;
                var bounds = wear.m_snow.localBounds;
                if (bounds.size.x > 0 && bounds.size.z > 0)
                {
                    snow.localScale = new Vector3(1.54f / bounds.size.x, .22f, .93f / bounds.size.z);
                    snow.localPosition = Vector3.up * (BedHeight - .006f) - Vector3.Scale(bounds.center, snow.localScale);
                }
            }
            var previous = wear.m_new;
            wear.m_new = wear.m_worn = wear.m_broken = body;
            // Fragment only the timber, never the decorations or their displayed food.
            wear.m_fragmentRoots = new[] { body };
            container.m_open = container.m_closed = null;
            UnityEngine.Object.DestroyImmediate(previous);
            UnityEngine.Object.DestroyImmediate(collider.gameObject);
            _spiritIcon = icon;
            _plainIcon = plain;
            _spirit = spirit;
            _wood = wood;
            if (visuals) prefab.AddComponent<FeedBarrelDisplay>();
        }
        catch (Exception ex)
        {
            FeedLikeGrandmaPlugin.Log.LogWarning($"Could not install {PrefabName} model. Keeping the storage barrel. {ex}");
        }
        finally
        {
            if (bundle) bundle!.Unload(false);
        }
    }

    private static void GetConfiguredContainerSize(out int columns, out int rows)
    {
        columns = FeedLikeGrandmaPlugin.FeedBarrelContainerColumns != null
            ? FeedLikeGrandmaPlugin.FeedBarrelContainerColumns.Value
            : DefaultColumns;
        rows = FeedLikeGrandmaPlugin.FeedBarrelContainerRows != null
            ? FeedLikeGrandmaPlugin.FeedBarrelContainerRows.Value
            : DefaultRows;
        columns = Mathf.Clamp(columns, MinColumns, MaxColumns);
        rows = Mathf.Clamp(rows, MinRows, MaxRows);
    }

    private static void RegisterWithZNetScene(ZNetScene zNetScene, GameObject prefab)
    {
        int hash = PrefabName.GetStableHashCode();
        if (prefab.GetComponent<ZNetView>() != null)
        {
            if (zNetScene.m_prefabs.All(existing => existing == null || existing.name != PrefabName))
            {
                zNetScene.m_prefabs.Add(prefab);
            }
        }
        else if (zNetScene.m_nonNetViewPrefabs.All(existing => existing == null || existing.name != PrefabName))
        {
            zNetScene.m_nonNetViewPrefabs.Add(prefab);
        }

        if (!zNetScene.NamedPrefabs().ContainsKey(hash))
        {
            zNetScene.NamedPrefabs().Add(hash, prefab);
        }
        else if (zNetScene.NamedPrefabs()[hash] == null || zNetScene.NamedPrefabs()[hash].name == PrefabName)
        {
            zNetScene.NamedPrefabs()[hash] = prefab;
        }
    }

    private static void RegisterWithHammer(ObjectDB? objectDb, GameObject prefab)
    {
        if ((object?)objectDb == null)
        {
            return;
        }

        GameObject? hammerPrefab = objectDb.GetItemPrefab("Hammer");
        ItemDrop? hammer = hammerPrefab == null ? null : hammerPrefab.GetComponent<ItemDrop>();
        PieceTable? pieceTable = hammer?.m_itemData.m_shared.m_buildPieces;
        if ((object?)pieceTable == null)
        {
            return;
        }

        pieceTable.m_pieces.RemoveAll(existing => existing == null || existing.name == PrefabName);
        if (!IsEnabled)
        {
            RefreshLocalBuildTable(pieceTable);
            return;
        }

        pieceTable.m_pieces.Add(prefab);
        RefreshLocalBuildTable(pieceTable);
    }

    private static void RefreshLocalBuildTable(PieceTable pieceTable)
    {
        if ((object?)Player.m_localPlayer == null || (object?)Player.m_localPlayer.GetBuildTool() == null)
        {
            return;
        }

        if (Player.m_localPlayer.GetBuildTool() == pieceTable)
        {
            ((Humanoid)Player.m_localPlayer).SetPlaceMode(pieceTable);
        }
    }

    private static IEnumerable<Piece.Requirement> BuildRequirements(ObjectDB objectDb, string recipeText)
    {
        if (string.IsNullOrWhiteSpace(recipeText))
        {
            yield break;
        }

        foreach (string rawPart in recipeText.Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries))
        {
            string[] itemAndAmount = rawPart.Trim().Split(new[] { ':' }, StringSplitOptions.RemoveEmptyEntries);
            if (itemAndAmount.Length == 0)
            {
                continue;
            }

            string itemName = itemAndAmount[0].Trim();
            int amount = 1;
            if (itemAndAmount.Length > 1)
            {
                int.TryParse(itemAndAmount[1].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out amount);
                amount = Mathf.Max(1, amount);
            }

            GameObject? itemPrefab = FindItemPrefab(objectDb, itemName);
            ItemDrop? itemDrop = itemPrefab == null ? null : itemPrefab.GetComponent<ItemDrop>();
            if ((object?)itemDrop == null)
            {
                FeedLikeGrandmaPlugin.Log.LogWarning($"{PrefabName} build ingredient '{itemName}' was not found.");
                continue;
            }

            yield return new Piece.Requirement
            {
                m_resItem = itemDrop,
                m_amount = amount,
                m_amountPerLevel = 0,
                m_recover = true
            };
        }
    }

    private static GameObject? FindItemPrefab(ObjectDB objectDb, string itemName)
    {
        GameObject? prefab = objectDb.GetItemPrefab(itemName);
        if ((object?)prefab != null)
        {
            return prefab;
        }

        int hash = itemName.GetStableHashCode();
        return objectDb.ItemHashes().TryGetValue(hash, out GameObject hashedPrefab) ? hashedPrefab : null;
    }

    private static GameObject? FindScenePrefab(string prefabName)
    {
        if ((object?)ZNetScene.instance == null)
        {
            return null;
        }

        GameObject? prefab = ZNetScene.instance.GetPrefab(prefabName);
        if ((object?)prefab != null)
        {
            return prefab;
        }

        int hash = prefabName.GetStableHashCode();
        return ZNetScene.instance.NamedPrefabs().TryGetValue(hash, out GameObject hashedPrefab) ? hashedPrefab : null;
    }

    private static GameObject EnsurePrefabContainer()
    {
        if ((object?)_prefabContainer != null)
        {
            return _prefabContainer;
        }

        _prefabContainer = new GameObject("FeedLikeGrandma Feed Barrel Prefabs");
        _prefabContainer.SetActive(false);
        UnityEngine.Object.DontDestroyOnLoad(_prefabContainer);
        return _prefabContainer;
    }
}
