using System;
using UnityEngine;

namespace FeedLikeGrandma;

// Only the root of a real world drop drives the visual. Stands copy "attach"
// without this component and temporary inventory clones have no valid network view.
internal sealed class TamingOrbDropVisual : MonoBehaviour
{
    private static readonly Vector3 InnerAxis = new Vector3(.52f, 1f, .12f).normalized;
    private static readonly Vector3 OuterAxis = new Vector3(-.57f, 1f, -.17f).normalized;
    [SerializeField] private Transform _anchor = null!;
    [SerializeField] private Transform _pivot = null!;
    [SerializeField] private Transform _innerRing = null!;
    [SerializeField] private Transform _outerRing = null!;
    [SerializeField] private MeshRenderer _core = null!;
    [SerializeField] private MeshRenderer _contents = null!;
    [SerializeField] private Material? _glass;
    [SerializeField] private Material? _portrait;
    private Quaternion _innerRest;
    private Quaternion _outerRest;
    private MeshFilter _filter = null!;
    private Material _opaque = null!;
    private Mesh _sphere = null!;
    private ZNetView _view = null!;
    private float _phase;
    private float _nextCheck;
    private bool _nearby;
    private byte[]? _itemBytes;

    internal static void Install(GameObject prefab, Material glass, Material portrait)
    {
        var pivot = prefab.transform.Find("attach/model");
        var anchor = prefab.transform.Find("Physics");
        var inner = pivot?.Find("InnerRing");
        var outer = pivot?.Find("OuterRing");
        var core = pivot?.Find("Core")?.GetComponent<MeshRenderer>();
        var contents = pivot?.Find("Contents")?.GetComponent<MeshRenderer>();
        if (!anchor || !pivot || !core || !contents || !inner || !outer)
        {
            FeedLikeGrandmaPlugin.Log.LogWarning("Taming Orb visual incomplete. Keeping the static model.");
            return;
        }
        var visual = prefab.AddComponent<TamingOrbDropVisual>();
        visual._anchor = anchor;
        visual._pivot = pivot!;
        visual._innerRing = inner!;
        visual._outerRing = outer!;
        visual._core = core!;
        visual._contents = contents!;
        if (portrait && portrait.shader.isSupported) visual._portrait = portrait;
        if (glass && glass.shader.isSupported) visual._glass = glass;
        else FeedLikeGrandmaPlugin.Log.LogWarning("Orb gel shader unavailable. Using creature portraits.");
    }

    private void Start()
    {
        _view = GetComponent<ZNetView>();
        if (!_view || !_view.IsValid() || !_core || !_anchor || !_contents || !GetComponent<ItemDrop>() ||
            (ZNet.instance && ZNet.instance.IsDedicated()))
        {
            enabled = false;
            return;
        }

        _innerRest = _innerRing.localRotation;
        _outerRest = _outerRing.localRotation;
        _opaque = _core.sharedMaterial;
        _sphere = _core.GetComponent<MeshFilter>().sharedMesh;
        _filter = _contents.GetComponent<MeshFilter>();
        uint seed = unchecked((uint)_view.GetZDO().m_uid.GetHashCode() * 2654435769u);
        _phase = (seed >> 16) * (2f * Mathf.PI / 65536f);
    }

    private void LateUpdate()
    {
        if (!_core || !_anchor || !_innerRing || !_outerRing) return;
        float now = Time.time;
        // isVisible describes a previous camera pass. Prime nearby drops before
        // their first frame, without rendering every creature in a loaded zone.
        bool check = now >= _nextCheck;
        if (check)
        {
            _nextCheck = now + .5f;
            Player player = Player.m_localPlayer;
            // Hysteresis prevents repeated reattachment at the range boundary.
            bool near = player && (_anchor.position - player.transform.position).sqrMagnitude <= (_nearby ? 100f : 64f);
            if (_nearby && !near) HideContents();
            _nearby = near;
        }
        if (!_nearby && !_core.isVisible) return;
        // Only the visual pivot floats. At the low point the outer arc still
        // clears the ground, and the physical drop and its ZDO stay put.
        float height = .29f + .05f * Mathf.Sin(now * (2f * Mathf.PI / 3.5f) + _phase);
        _pivot.SetPositionAndRotation(_anchor.position + Vector3.up * height, Quaternion.identity);
        float phase = _phase * Mathf.Rad2Deg;
        _innerRing.localRotation = Quaternion.AngleAxis(now * 60f + phase, InnerAxis) * _innerRest;
        _outerRing.localRotation = Quaternion.AngleAxis(-now * 40f - phase, OuterAxis) * _outerRest;
        _core.transform.localRotation = Quaternion.AngleAxis(now * 24f + phase, Vector3.up);

        if (!check || !_nearby || !_view || !_view.IsValid() || !ZNetScene.instance) return;

        ZDO zdo = _view.GetZDO();
        byte[]? bytes = zdo.GetByteArray(ZDOVars.s_itemData);
        // Movement also bumps the ZDO revision. Only a replacement item blob
        // warrants deserialization or a new portrait lookup.
        if (ReferenceEquals(bytes, _itemBytes)) return;
        HideContents();
        _itemBytes = bytes;
        if (bytes == null) return;
        try
        {
            GameObject? creature = TamingOrbSystem.GetDroppedOrbCreature(zdo);
            if (!creature) return;
            var model = _glass ? OrbMiniature.Get(creature!) : null;
            if (model != null && model.Mesh)
            {
                _filter.sharedMesh = model.Mesh;
                _contents.sharedMaterials = model.Materials;
                _contents.transform.localScale = Vector3.one * (_sphere.bounds.extents.x * .84f);
                _contents.transform.localRotation = Quaternion.Euler(0f, 112f, 0f);
                _core.sharedMaterial = _glass;
            }
            else
            {
                if (!_portrait) return;
                Texture2D? texture = TamingOrbSystem.GetCreaturePortrait(creature!.name)?.texture;
                if (!texture) return;
                _filter.sharedMesh = _sphere;
                _contents.sharedMaterials = new[] { _portrait! };
                _contents.transform.localScale = Vector3.one * 1.026f;
                _contents.transform.localRotation = Quaternion.identity;
                var properties = new MaterialPropertyBlock();
                properties.SetTexture("_MainTex", texture);
                _contents.SetPropertyBlock(properties);
            }
            _contents.enabled = true;
        }
        catch (Exception ex)
        {
            FeedLikeGrandmaPlugin.Log.LogDebug($"Could not display dropped orb contents: {ex.Message}");
        }
    }

    private void HideContents()
    {
        _itemBytes = null;
        if (!_contents.enabled) return;
        _contents.enabled = false;
        _contents.SetPropertyBlock(null);
        _core.sharedMaterial = _opaque;
    }
}
