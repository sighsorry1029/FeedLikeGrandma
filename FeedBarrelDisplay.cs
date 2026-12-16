using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace FeedLikeGrandma;

// One passive display on a live client container. Nothing here owns, saves or drops items.
internal sealed class FeedBarrelDisplay : MonoBehaviour
{
    private const int Columns = 4;
    private const int Slots = Columns * 3;
    private static readonly Dictionary<GameObject, GameObject?> Templates = new();
    private static int _generation;
    private readonly GameObject?[] _sources = new GameObject?[Slots];
    private readonly GameObject?[] _models = new GameObject?[Slots];
    private readonly List<ItemDrop.ItemData> _sorted = new(Slots);
    private Container _container = null!;
    private Inventory? _inventory;
    private GameObject? _display;
    private int _seenGeneration;
    private bool _dirty;

    internal static void ClearTemplates()
    {
        foreach (var template in Templates.Values)
            if (template) Destroy(template);
        Templates.Clear();
        _generation++;
    }

    private void Start()
    {
        _container = GetComponent<Container>();
        if (!_container || !_container.NetworkView() || !_container.NetworkView().IsValid() ||
            _container.GetInventory() == null || (ZNet.instance && ZNet.instance.IsDedicated()))
        {
            enabled = false; // Placement ghost or non-world clone.
            return;
        }

        _inventory = _container.GetInventory();
        Subscribe();
    }

    private void OnEnable()
    {
        if (_inventory != null) Subscribe();
    }

    private void Subscribe()
    {
        _inventory!.m_onChanged += MarkDirty;
        _dirty = true;
        InvokeRepeating(nameof(Refresh), .04f, .5f);
    }

    private void OnDisable()
    {
        CancelInvoke(nameof(Refresh));
        if (_inventory != null) _inventory.m_onChanged -= MarkDirty;
        if (_display) _display!.SetActive(false);
    }

    // Inventory.Load fires the callback during reconstruction. Read the final list later.
    private void MarkDirty() => _dirty = true;

    private bool CanShow()
    {
        var player = Player.m_localPlayer;
        return player && (player.transform.position - transform.position).sqrMagnitude < 20f * 20f &&
               _container.NetworkView() && _container.NetworkView().IsValid() &&
               (_container.m_privacy == Container.PrivacySetting.Public ||
                (_container.m_privacy == Container.PrivacySetting.Private &&
                 _container.ContainerPiece() && _container.ContainerPiece().GetCreator() == player.GetPlayerID())) &&
               (!_container.m_checkGuardStone || PrivateArea.CheckAccess(transform.position, 0f, flash: false));
    }

    private void Refresh()
    {
        if (_inventory == null || !_container) return;
        if (_inventory.NrOfItems() == 0)
        {
            if (_dirty && _display)
            {
                _display!.SetActive(false);
                for (int slot = 0; slot < Slots; slot++) SetSlot(slot, null);
                _dirty = false;
            }
            return;
        }
        if (!CanShow())
        {
            if (_display && _display!.activeSelf) _display.SetActive(false);
            return;
        }

        if (!_display)
        {
            _display = new GameObject("FeedDisplay");
            _display.transform.SetParent(transform, false);
            _dirty = true;
        }

        if (_dirty || _generation != _seenGeneration)
        {
            // Never reorder GetAllItems(): the feeding AI uses that list's order.
            _sorted.Clear();
            _sorted.AddRange(_inventory.GetAllItems());
            _sorted.Sort((a, b) => a.m_gridPos.y != b.m_gridPos.y
                ? a.m_gridPos.y.CompareTo(b.m_gridPos.y) : a.m_gridPos.x.CompareTo(b.m_gridPos.x));
            int index = 0;
            foreach (var item in _sorted)
            {
                if (item.m_stack <= 0 || item.m_shared == null) continue;
                var source = item.m_dropPrefab;
                if (!source && ObjectDB.instance) ObjectDB.instance.TryGetItemPrefab(item.m_shared, out source);
                if (!source) continue;
                SetSlot(index++, GetTemplate(source));
                if (index == Slots) break;
            }
            _sorted.Clear();
            while (index < Slots) SetSlot(index++, null);
            _seenGeneration = _generation;
            _dirty = false;
        }
        if (!_display!.activeSelf) _display.SetActive(true);
    }

    private void SetSlot(int index, GameObject? template)
    {
        if (ReferenceEquals(_sources[index], template)) return;
        if (_models[index])
        {
            _models[index]!.SetActive(false);
            Destroy(_models[index]);
            _models[index] = null;
        }
        _sources[index] = template;
        if (!template) return;
        var model = Instantiate(template!, _display!.transform, false);
        model.transform.localPosition = new Vector3((index % Columns - 1.5f) * .373f,
            FeedBarrelSystem.BedHeight, (index / Columns - 1) * .30f);
        model.SetActive(true);
        _models[index] = model;
    }

    private static GameObject? GetTemplate(GameObject source)
    {
        if (Templates.TryGetValue(source, out var cached)) return cached;

        // Never instantiate the item, even temporarily. Copy only static geometry
        // from its stand visual, falling back to the root for grains and honey.
        var root = new GameObject(source.name);
        root.SetActive(false);
        try
        {
            var attach = ItemStand.GetAttachPrefab(source);
            var visual = attach ? ItemStand.GetAttachGameObject(attach) : source;
            var pose = (attach ? attach : source).transform;
            var pivot = new GameObject("Model").transform;
            pivot.SetParent(root.transform, false);
            pivot.localRotation = pose.localRotation;
            pivot.localScale = pose.localScale;
            var offsets = source.GetComponent<ItemDrop>()?.m_itemData?.m_shared?.m_itemStandOffsets;
            if (offsets != null)
            {
                ItemStand.OrientationSettings? lowest = null;
                foreach (var offset in offsets)
                {
                    if ((offset.m_orientations & ItemStand.Orientation.Horizontal) == 0) continue;
                    if (lowest == null || offset.m_position.y < lowest.m_position.y) lowest = offset;
                }
                if (lowest != null)
                {
                    pivot.localRotation *= Quaternion.Euler(lowest.m_rotation);
                    pivot.localScale = Vector3.Scale(pivot.localScale, lowest.m_scale);
                }
            }

            int parts = 0;
            Bounds bounds = default;
            CopyGeometry(visual.transform, pivot, ref parts, ref bounds);
            var size = bounds.size;
            // Set long, narrow foods diagonally and fit their rotated footprint.
            if (size.x > 1.8f * size.z)
            {
                root.transform.localRotation = Quaternion.Euler(0f, -17f, 0f);
                float angle = Mathf.Deg2Rad * 17f;
                size = new Vector3(Mathf.Cos(angle)*size.x + Mathf.Sin(angle)*size.z, size.y,
                    Mathf.Sin(angle)*size.x + Mathf.Cos(angle)*size.z);
            }
            float factor = Mathf.Max(size.x / .316f, size.z / .251f, size.y / .211f);
            if (parts > 0 && factor > .0001f && !float.IsInfinity(factor))
            {
                pivot.localPosition = -new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);
                root.transform.localScale = Vector3.one / factor;
                Templates.Add(source, root);
                return root;
            }
        }
        catch (Exception ex)
        {
            FeedLikeGrandmaPlugin.Log.LogDebug($"Skipping Feed Barrel display for {source.name}: {ex.Message}");
        }
        Destroy(root);
        Templates.Add(source, null);
        return null;
    }

    private static void CopyGeometry(Transform source, Transform target, ref int parts, ref Bounds bounds)
    {
        if (source.TryGetComponent(out MeshRenderer original) && original.enabled &&
            source.TryGetComponent(out MeshFilter filter) && filter.sharedMesh)
        {
            var mesh = filter.sharedMesh;
            target.gameObject.AddComponent<MeshFilter>().sharedMesh = mesh;
            var renderer = target.gameObject.AddComponent<MeshRenderer>();
            renderer.sharedMaterials = original.sharedMaterials;
            renderer.shadowCastingMode = ShadowCastingMode.Off;
            var matrix = target.localToWorldMatrix;
            var local = mesh.bounds;
            for (int i = 0; i < 8; i++)
            {
                Vector3 corner = matrix.MultiplyPoint3x4(new Vector3(
                    (i & 1) == 0 ? local.min.x : local.max.x,
                    (i & 2) == 0 ? local.min.y : local.max.y,
                    (i & 4) == 0 ? local.min.z : local.max.z));
                if (parts == 0 && i == 0) bounds = new Bounds(corner, Vector3.zero);
                else bounds.Encapsulate(corner);
            }
            parts++;
        }
        foreach (Transform child in source)
        {
            if (parts >= 16) break;
            if (!child.gameObject.activeSelf || !child.GetComponentInChildren<MeshRenderer>(true)) continue;
            var part = new GameObject(child.name).transform;
            part.SetParent(target, false);
            part.localPosition = child.localPosition;
            part.localRotation = child.localRotation;
            part.localScale = child.localScale;
            CopyGeometry(child, part, ref parts, ref bounds);
        }
    }
}
