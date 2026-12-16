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
        RegisterPersistentPrefabCore(objectDb ?? ObjectDB.instance, initializing: false);
    }

    internal static void RegisterPersistentPrefab(ObjectDB? objectDb = null)
    {
        RegisterPersistentPrefabCore(objectDb ?? ObjectDB.instance, initializing: true);
    }

    private static void RegisterPersistentPrefabCore(ObjectDB? objectDb, bool initializing)
    {
        GameObject? prefab = EnsurePrefab();
        if ((object?)prefab == null)
        {
            return;
        }

        ConfigurePrefab(prefab, objectDb, initializing);
        if ((object?)ZNetScene.instance != null)
        {
            RegisterWithZNetScene(ZNetScene.instance, prefab);
        }

        FeedAutoFeedSystem.RefreshRegisteredContainerSizes();
        // Layout providers snapshot Hammer membership before the deferred refresh.
        RegisterWithHammer(objectDb, prefab);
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
        if (_prefab) return _prefab;
        if (!ZNetScene.instance) return null;

        GameObject? existing = FindScenePrefab(PrefabName);
        if (existing) return _prefab = existing;

        bool visuals = SystemInfo.graphicsDeviceType != GraphicsDeviceType.Null &&
                       !(ZNet.instance && ZNet.instance.IsDedicated());
        AssetBundle? bundle = null;
        GameObject? prefab = null;
        try
        {
            using Stream stream = typeof(FeedBarrelSystem).Assembly.GetManifestResourceStream("FeedLikeGrandma.ElderBarrel")
                ?? throw new InvalidDataException("Missing Feed Barrel bundle.");
            using MemoryStream data = new();
            stream.CopyTo(data);
            bundle = AssetBundle.LoadFromMemory(data.ToArray());
            if (!bundle) throw new InvalidDataException("Invalid Feed Barrel bundle.");

            var source = bundle!.LoadAsset<GameObject>(visuals ? "flg_feedbarrel" : "flg_feedbarrel_server");
            if (!source || source.name != PrefabName || !source.GetComponent<ZNetView>() ||
                !source.GetComponent<Piece>() || !source.GetComponent<Container>() ||
                !source.TryGetComponent(out WearNTear wear) || !wear.m_new || !wear.m_new.GetComponent<BoxCollider>())
                throw new InvalidDataException("Incomplete Feed Barrel prefab.");

            // Keep ZNetView and Container dormant until the game spawns a real instance.
            prefab = UnityEngine.Object.Instantiate(source, EnsurePrefabContainer().transform);
            prefab.name = PrefabName;
            var piece = prefab.GetComponent<Piece>();
            var container = prefab.GetComponent<Container>();
            wear = prefab.GetComponent<WearNTear>();
            piece.m_placeEffect = Effects("vfx_Place_chest", "sfx_build_hammer_wood");
            container.m_openEffects = Effects("sfx_chest_open");
            container.m_closeEffects = Effects("sfx_chest_close");
            wear.m_hitEffect = Effects("vfx_SawDust");
            wear.m_destroyedEffect = Effects("vfx_SawDust", "sfx_wood_destroyed");

            _spiritIcon = piece.m_icon;
            _plainIcon = bundle.LoadAsset<Sprite>("plainIcon");
            if (visuals)
            {
                _spirit = wear.m_new.GetComponent<MeshRenderer>().sharedMaterial;
                _wood = bundle.LoadAsset<Material>("wood");
                // Resolve the shared inventory artwork once, without depending on a donor chest.
                container.m_bkg = Resources.FindObjectsOfTypeAll<Sprite>().FirstOrDefault(s => s && s.name == "chest_blue_bkg");
                prefab.AddComponent<FeedBarrelDisplay>();
            }
            return _prefab = prefab;
        }
        catch (Exception ex)
        {
            if (prefab) UnityEngine.Object.Destroy(prefab);
            FeedLikeGrandmaPlugin.Log.LogError($"Failed to load {PrefabName}: {ex}");
            return null;
        }
        finally
        {
            if (bundle) bundle!.Unload(false);
        }
    }

    private static EffectList Effects(params string[] names)
    {
        return new EffectList
        {
            m_effectPrefabs = names.Select(FindScenePrefab).Where(fx => fx)
                .Select(fx => new EffectList.EffectData { m_prefab = fx, m_childTransform = "" }).ToArray()
        };
    }

    private static void ConfigurePrefab(GameObject prefab, ObjectDB? objectDb, bool initializing)
    {
        Piece? piece = prefab.GetComponent<Piece>();
        if ((object?)piece != null)
        {
            piece.m_name = FeedLocalization.FeedBarrelNameToken;
            piece.m_description = FeedLocalization.FeedBarrelDescriptionToken;
            Sprite? icon = UseEctoplasm ? _spiritIcon : _plainIcon;
            if (icon) piece.m_icon = icon;

            // The station and ingredients must be the live world's registered objects.
            if (!piece.m_craftingStation)
                piece.m_craftingStation = FindScenePrefab("piece_workbench")?.GetComponent<CraftingStation>();
            var requirements = (object?)objectDb == null ? null
                : BuildRequirements(objectDb, FeedLikeGrandmaPlugin.FeedBarrelRecipe.Value, initializing);
            piece.m_enabled = IsEnabled && piece.m_craftingStation && requirements != null;
            piece.m_resources = requirements ?? Array.Empty<Piece.Requirement>();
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

    private static Piece.Requirement[]? BuildRequirements(ObjectDB objectDb, string recipeText, bool initializing)
    {
        if (string.IsNullOrWhiteSpace(recipeText))
        {
            return Array.Empty<Piece.Requirement>();
        }

        var requirements = new List<Piece.Requirement>();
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
                // ObjectDB can still be incomplete. Retry after all providers have registered.
                if (initializing) return null;
                FeedLikeGrandmaPlugin.Log.LogWarning($"{PrefabName} build ingredient '{itemName}' was not found.");
                continue;
            }

            requirements.Add(new Piece.Requirement
            {
                m_resItem = itemDrop,
                m_amount = amount,
                m_amountPerLevel = 0,
                m_recover = true
            });
        }
        return requirements.ToArray();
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
