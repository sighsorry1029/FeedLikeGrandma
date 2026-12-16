using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

// Exercise the real local request path. Delay the first request only, then let
// the mod's normal one-second retry reach the local server. No external peers.
internal static class OrbEffects
{
    private const string Capture = "FLG_OrbCaptureRequestServer_v3";
    private const string Release = "FLG_OrbReleaseRequestServer_v3";
    private const string Observer = "FLG_OrbEffect_v1";
    private static string held;
    private static int attempts, notifications, requests;
    private static int centerMessages;
    private static GameObject firstFx;
    private static Transform Root => GameObject.Find("FLG Orb Effects")?.transform;
    private static int Active => Root ? Root.childCount : 0;

    private static void ObserveMessage(MessageHud.MessageType __0)
    {
        if (__0 == MessageHud.MessageType.Center) centerMessages++;
    }

    private static bool ObserveRpc(string __2)
    {
        if (__2 == Observer) notifications++;
        if (__2 == Capture || __2 == Release) requests++;
        if (__2 != held || ++attempts != 1) return true;
        firstFx = Active == 1 ? Root.GetChild(0).gameObject : null;
        return false;
    }

    private static void Require(bool ok, string reason)
    {
        if (!ok) throw new InvalidOperationException(reason);
    }

    internal static IEnumerator Run(Action<string> log)
    {
        var effects = AccessTools.TypeByName("FeedLikeGrandma.TamingOrbEffects");
        var system = AccessTools.TypeByName("FeedLikeGrandma.TamingOrbSystem");
        var bundle = (AssetBundle)AccessTools.Field(effects, "_bundle").GetValue(null);
        Require(bundle, "Orb effect bundle missing");
        foreach (string name in new[] { "capture", "release" })
        for (int i = 0; i < 3; i++)
        {
            var clip = bundle.LoadAsset<AudioClip>(name+i);
            Require(clip && clip.preloadAudioData && clip.loadState == AudioDataLoadState.Loaded,
                name+i+" not preloaded");
            log(clip.name+" Loaded preloaded=True");
        }
        var player = Player.m_localPlayer;
        var controls = player.GetComponent<PlayerController>();
        if (controls) controls.enabled = false;
        var inv = player.GetInventory();
        var orb = ObjectDB.instance.GetItemPrefab("FLG_TamingOrb");
        inv.AddItem(orb, 1);
        var item = inv.GetAllItems().Single(i => i.m_dropPrefab == orb);
        inv.AddItem(orb, 1);
        var spare = inv.GetAllItems().Single(i => i.m_dropPrefab == orb && i != item);
        var empty = item.GetIcon();
        bool Pending() => item.m_customData.ContainsKey("flg.tame.pending");
        bool Filled() => item.m_customData.ContainsKey("flg.tame.payload");
        player.SetLookDir(Vector3.forward);
        player.FaceLookDirection();
        var wolf = Object.Instantiate(ZNetScene.instance.GetPrefab("Wolf"), player.transform.position + 1.5f*Vector3.forward, Quaternion.identity);
        var tameable = wolf.GetComponent<Tameable>();
        var actor = wolf.GetComponent<Character>();
        actor.GetComponent<BaseAI>().enabled = false;
        yield return new WaitForSeconds(.25f);
        tameable.UseItem(player, item);
        Require(!Pending() && !Filled() && Active == 0, "Wild wolf was accepted or emitted an effect");
        log("Local rejection (wild wolf): no effect or pending data");
        actor.SetTamed(true);
        var boar = Object.Instantiate(ZNetScene.instance.GetPrefab("Boar"), player.transform.position + 2f*Vector3.right, Quaternion.identity);
        boar.GetComponent<BaseAI>().enabled = false;
        boar.GetComponent<Character>().SetTamed(true);
        var other = boar.GetComponent<Tameable>();
        yield return new WaitForSeconds(.15f);

        var hook = new Harmony("local.FLG.OrbEffects");
        var send = AccessTools.Method(typeof(ZRoutedRpc), "InvokeRoutedRPC",
            new[] { typeof(long), typeof(ZDOID), typeof(string), typeof(object[]) });
        var config = BepInEx.Bootstrap.Chainloader.PluginInfos["sighsorry.FeedLikeGrandma"].Instance.Config;
        var notices = config[new BepInEx.Configuration.ConfigDefinition("01 - General", "Show Taming Orb Center Messages")];
        var saved = notices.BoxedValue;
        var notify = AccessTools.Method(AccessTools.TypeByName("FeedLikeGrandma.FeedLocalization"), "Message");
        var response = AccessTools.Method(system, "ShowOrbRejection");
        void Notify(string token) => notify.Invoke(null, new object[] { player, token, new object[] { "Wolf" } });
        void Reply(string text) => response.Invoke(null, new object[] { player, text });
        try
        {
            hook.Patch(send, prefix: new HarmonyMethod(typeof(OrbEffects), nameof(ObserveRpc)));
            hook.Patch(AccessTools.Method(typeof(MessageHud), "ShowMessage"),
                prefix: new HarmonyMethod(typeof(OrbEffects), nameof(ObserveMessage)));
            Require(notices.DefaultValue.ToString() == "On", "Orb notices should default to On");
            notices.BoxedValue = notices.DefaultValue;
            centerMessages = 0;
            Notify("$flg_taming_orb_captured");
            Notify("$flg_taming_orb_released");
            Reply("$flg_taming_orb_retry");
            Reply("$flg_taming_orb_pending");
            Require(centerMessages == 4, "Default confirmations or remote wait notices missing");
            notices.BoxedValue = Enum.Parse(saved.GetType(), "Off");
            Reply("$flg_taming_orb_retry");
            Reply("$flg_taming_orb_pending");
            Require(centerMessages == 4, "Remote wait notices still visible");
            Notify("$flg_taming_orb_recovery_blocked");
            Notify("$flg_taming_orb_recovered");
            Notify("$flg_taming_orb_data_invalid");
            Notify("$flg_feed_no_matching_item");
            Reply("Unknown server reason");
            Require(centerMessages == 9, "Recovery, error or non-Orb message suppressed");
            log("PASS default On, remote waits, recovery, errors and unrelated messages");
            foreach (bool capture in new[] { true, false })
            {
                centerMessages = 0;
                var name = capture ? "capture" : "release";
                held = capture ? Capture : Release;
                attempts = 0;
                firstFx = null;
                if (capture) tameable.UseItem(player, item);
                else player.UseItem(inv, item, false);
                Require(attempts == 1 && firstFx && Pending(), name+" missing before first RPC");
                int before = requests;
                other.UseItem(player, spare);
                Require(requests == before && Pending() && Active == 1 &&
                    !spare.m_customData.ContainsKey("flg.tame.orbId"), name+" overlap while pending");
                log(name+" pending: second Orb untouched, no extra request or effect");
                var source = firstFx.GetComponent<AudioSource>();
                var particles = firstFx.GetComponentsInChildren<ParticleSystem>();
                Require(source && source.clip && source.clip.name.StartsWith(name) && source.isPlaying &&
                    particles.Length > 0 && !firstFx.GetComponentInChildren<ZNetView>(), name+" missing local cue");
                log($"{name} SAME FRAME={Time.frameCount} beforeRPC=True cue={source.clip.name} isPlaying={source.isPlaying}");
                yield return new WaitForSecondsRealtime(.10f);
                log($"{name} samples={source.timeSamples} particles={particles.Sum(p=>p.particleCount)}");
                Require(source.timeSamples > 0 && particles.Any(p=>p.particleCount>0), name+" cue did not advance");
                float deadline = Time.realtimeSinceStartup + 7f;
                while ((Pending() || Filled() != capture || (capture && wolf)) && Time.realtimeSinceStartup < deadline)
                    yield return null;
                log($"{name} requests={attempts} active={Active} pending={Pending()} notifications={notifications}");
                Require(!Pending() && Filled() == capture && attempts >= 2 && notifications == 0 &&
                     Active <= 1 && (!capture || !wolf), name+" retry or confirmation failed");
                held = null;
                // The first RPC was delayed for a second. The cooldown starts on confirmation.
                before = requests;
                yield return new WaitForSecondsRealtime(.7f);
                if (capture) player.UseItem(inv, item, false);
                else other.UseItem(player, spare);
                Require(requests == before && !Pending() && Filled() == capture,
                    name+" cooldown did not block the next action");
                Require(centerMessages == 0, name+" pending, confirmation or cooldown shown while Off");
                log(name+" +0.7s: no new request");
                yield return new WaitForSecondsRealtime(.4f);
                if (!capture)
                {
                    // A stale server position makes the host reject an otherwise valid local capture.
                    var zdo = boar.GetComponent<ZNetView>().GetZDO();
                    var position = zdo.GetPosition();
                    try
                    {
                        zdo.SetPosition(player.transform.position + Vector3.right * 12f);
                        other.UseItem(player, spare);
                    }
                    finally { zdo.SetPosition(position); }
                    Require(requests == before+1 && !spare.m_customData.ContainsKey("flg.tame.pending") &&
                        !spare.m_customData.ContainsKey("flg.tame.payload") && boar, "Expected a clean server rejection after cooldown");
                    Require(centerMessages == 1, "Server rejection hidden while Off");
                    other.UseItem(player, spare);
                    Require(requests == before+1, "Rapid retry after rejection reached the server");
                    Require(centerMessages == 1, "Rapid retry notice shown while Off");
                    notices.BoxedValue = notices.DefaultValue;
                    yield return new WaitForSecondsRealtime(.35f);
                    other.UseItem(player, spare);
                    Require(requests == before+2, "Normal retry did not reach the server");
                    // The server confirms capture after it observes the queued ZDO deletion.
                    deadline = Time.realtimeSinceStartup + 7f;
                    while ((spare.m_customData.ContainsKey("flg.tame.pending") || boar) && Time.realtimeSinceStartup < deadline)
                        yield return null;
                    Require(!boar && spare.m_customData.ContainsKey("flg.tame.payload") &&
                        !spare.m_customData.ContainsKey("flg.tame.pending"), "Retried capture did not commit");
                    Require(centerMessages == 2, "Capture confirmation missing after switching back On");
                    log("PASS Orb notices Off during capture/release, server rejection visible, On restored live");
                    log("PASS shared 1s cooldown, server rejection, rapid retry blocked and later capture");
                    yield return new WaitForSecondsRealtime(2.3f);
                }
                Require(Active == 0, name+" effects survived cleanup");
            }
            int count = Character.GetAllCharacters().Count(c => c && c.name.StartsWith("Wolf") && c.IsTamed());
            Require(item.GetIcon() == empty && count == 1, "Release did not restore the icon and one wolf");
            var effect = AccessTools.Method(system, "SendOrbEffect");
            var tx = Guid.NewGuid().ToString("N");
            var packet = new object[] { long.MinValue, tx, true, player.transform.position, "Wolf".GetStableHashCode() };
            effect.Invoke(null, packet);
            effect.Invoke(null, packet);
            log($"Simulated remote requester, confirmed packets={notifications} local observer rendered={Active}");
            Require(notifications == 2 && Active == 1, "Observer duplicate was not suppressed");
            yield return new WaitForSecondsRealtime(2.3f);
            Require(Active == 0, "Observer effect survived cleanup");
            log("PASS immediate local capture & release, retry, rejection, cooldown, observer duplicate, cleanup");
        }
        finally
        {
            hook.UnpatchSelf();
            notices.BoxedValue = saved;
        }
    }
}
