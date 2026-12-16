using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEngine.Audio;
using Object = UnityEngine.Object;

namespace FeedLikeGrandma;

internal static partial class TamingOrbSystem
{
    private const string OrbEffectRpc = "FLG_OrbEffect_v1";
    private const float OrbEffectRange = 60f;

    // A local cue acknowledges use, not server approval. Only the initial request
    // reaches this point. A missing effect must never prevent sending the request.
    private static void PlayOrbUseEffect(Player player, string transaction, string prefab, Vector3 position, ZDOID? target = null)
    {
        try
        {
            if (player != Player.m_localPlayer || Headless || !ZNetScene.instance) return;
            if (target.HasValue)
            {
                GameObject creature = ZNetScene.instance.FindInstance(target.Value);
                if (!creature) return;
                position = creature.transform.position;
            }
            long now = OrbNetworkTimeTicks();
            TamingOrbEffects.Play(Guid.ParseExact(transaction, "N"), now, now, target.HasValue, position, prefab.GetStableHashCode());
        }
        catch (Exception error)
        {
            FeedLikeGrandmaPlugin.Log.LogWarning($"Could not play Taming Orb use effect: {error.Message}");
        }
    }

    // Observers see only newly persisted successes. Exclude the requester even
    // when confirmation arrives after the short packet replay window.
    private static void SendOrbEffect(long requester, string transaction, bool capture, Vector3 position, int prefab)
    {
        try
        {
            ZPackage packet = new();
            packet.Write(transaction);
            packet.Write(OrbNetworkTimeTicks());
            packet.Write(capture);
            packet.Write(position);
            packet.Write(prefab);
            ZRoutedRpc rpc = ZRoutedRpc.instance;
            foreach (ZNetPeer peer in ZNet.instance.GetPeers())
            {
                if (peer.m_uid != requester && peer.IsReady() &&
                    (peer.m_refPos - position).sqrMagnitude <= OrbEffectRange * OrbEffectRange)
                    rpc.InvokeRoutedRPC(peer.m_uid, OrbEffectRpc, packet);
            }
            if (!ZNet.instance.IsDedicated() && rpc.PeerId() != requester)
                rpc.InvokeRoutedRPC(rpc.PeerId(), OrbEffectRpc, packet);
        }
        catch (Exception error)
        {
            FeedLikeGrandmaPlugin.Log.LogWarning($"Could not send Taming Orb effect: {error.Message}");
        }
    }

    private static void ReceiveOrbEffect(long sender, ZPackage packet)
    {
        if (!IsOrbMessageFromServer(sender) || ZNet.instance == null || ZNet.instance.IsDedicated() ||
            Player.m_localPlayer == null || ZNetScene.instance == null) return;
        try
        {
            if (packet.Size() > 96 || !Guid.TryParseExact(packet.ReadString(), "N", out Guid id)) return;
            long sent = packet.ReadLong();
            bool capture = packet.ReadBool();
            Vector3 position = packet.ReadVector3();
            int prefab = packet.ReadInt();
            if (packet.GetPos() != packet.Size() ||
                !((position - Player.m_localPlayer.transform.position).sqrMagnitude <= OrbEffectRange * OrbEffectRange))
                return;
            TamingOrbEffects.Play(id, sent, OrbNetworkTimeTicks(), capture, position, prefab);
        }
        catch (Exception error)
        {
            FeedLikeGrandmaPlugin.Log.LogWarning($"Could not play Taming Orb effect: {error.Message}");
        }
    }
}

// The bundle contains only local, non-looping particle systems and audio. No ZNetViews.
internal static class TamingOrbEffects
{
    private static readonly Queue<(Guid Id, long Sent)> Recent = new();
    private const long Lifetime = 5 * TimeSpan.TicksPerSecond;
    private static AssetBundle? _bundle;
    private static (GameObject Template, AudioClip[] Clips) _capture, _release;
    private static GameObject? _root;
    private static AudioMixer? _mixer;
    private static AudioMixerGroup? _sfx;
    private static int _captureTake, _releaseTake;

    internal static bool Accept(Guid id, long sent, long now)
    {
        if (sent < now - Lifetime || sent > now + Lifetime) return false;
        while (Recent.Count > 0 && Recent.Peek().Sent < now - Lifetime) Recent.Dequeue();
        foreach (var previous in Recent)
            if (previous.Id == id) return false;
        Recent.Enqueue((id, sent));
        return true;
    }

    internal static void Preload()
    {
        try
        {
            using Stream stream = typeof(TamingOrbEffects).Assembly.GetManifestResourceStream("FeedLikeGrandma.OrbEffects")
                ?? throw new InvalidDataException("Missing Orb effects bundle.");
            using MemoryStream data = new();
            stream.CopyTo(data);
            _bundle = AssetBundle.LoadFromMemory(data.ToArray());
            if (!_bundle) throw new InvalidDataException("Invalid Orb effects bundle.");
            _capture = Load(_bundle!, "capture");
            _release = Load(_bundle!, "release");
        }
        catch (Exception error)
        {
            FeedLikeGrandmaPlugin.Log.LogWarning($"Could not preload Taming Orb effects: {error.Message}");
        }
    }

    private static (GameObject, AudioClip[]) Load(AssetBundle bundle, string name)
    {
        var clips = new AudioClip[3];
        for (int i = 0; i < clips.Length; i++)
            clips[i] = bundle.LoadAsset<AudioClip>(name + i);
        return (bundle.LoadAsset<GameObject>(name), clips);
    }

    internal static void Play(Guid id, long sent, long now, bool capture, Vector3 position, int prefab)
    {
        if (!Accept(id, sent, now)) return;
        var (template, clips) = capture ? _capture : _release;
        if (!template) return;

        // Observers can receive the cue after the captured instance disappears.
        GameObject creature = ZNetScene.instance.GetPrefab(prefab);
        CapsuleCollider? capsule = creature ? creature.GetComponent<CapsuleCollider>() : null;
        float height = capsule ? capsule!.height * Mathf.Abs(capsule.transform.localScale.y) : 1.5f;
        float radius = capsule ? capsule!.radius * Mathf.Abs(capsule.transform.localScale.x) : .5f;
        float scale = Mathf.Clamp(Mathf.Max(height * .56f, radius * 1.18f), .55f, 2.6f);
        position.y += Mathf.Clamp(height * .46f, .32f, 2.8f);
        if (!_root) _root = new GameObject("FLG Orb Effects");
        GameObject fx = Object.Instantiate(template, position, Quaternion.identity, _root!.transform);
        Object.Destroy(fx, 2f);
        fx.transform.localScale = Vector3.one * scale;

        int take = capture ? _captureTake : _releaseTake;
        if (capture) _captureTake = (take + 1) % clips.Length;
        else _releaseTake = (take + 1) % clips.Length;
        AudioSource source = fx.GetComponent<AudioSource>();
        AudioClip clip = clips[take];
        if (!source || !clip) return;
        AudioMixer? mixer = AudioMan.instance ? AudioMan.instance.m_masterMixer : null;
        if (_mixer != mixer)
        {
            _mixer = mixer;
            _sfx = null;
            if (mixer)
                foreach (AudioMixerGroup group in mixer!.FindMatchingGroups("SFX"))
                    if (group.name == "SFX") { _sfx = group; break; }
        }
        if (_sfx) source.outputAudioMixerGroup = _sfx;
        source.volume = .86f * (!_sfx && mixer ? Mathf.Clamp01(AudioMan.GetSFXVolume()) : 1f);
        source.clip = clip;
        source.Play();
    }

    internal static void Clear()
    {
        Recent.Clear();
        if (_root) Object.Destroy(_root);
        _root = null;
        _sfx = null;
        _mixer = null;
        _capture = _release = default;
        if (_bundle) _bundle!.Unload(true);
        _bundle = null;
    }
}
