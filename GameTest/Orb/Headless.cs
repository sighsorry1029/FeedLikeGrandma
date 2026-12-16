using System;
using System.Linq;
using System.Collections;
using UnityEngine;
using Object=UnityEngine.Object;
internal static class OrbHeadless {
internal static IEnumerator Run(Action<string> log) {
    var fx=HarmonyLib.AccessTools.TypeByName("FeedLikeGrandma.TamingOrbEffects");
    if(HarmonyLib.AccessTools.Field(fx,"_bundle").GetValue(null)!=null)throw new Exception("FX loaded on null graphics");
    log("No FX bundle loaded");
    var trough=ZNetScene.instance.GetPrefab("FLG_FeedBarrel");
    var box=trough.GetComponentInChildren<BoxCollider>(true);
    var wear=trough.GetComponent<WearNTear>();
    var snow=wear.m_snow;
    if(snow)log($"Snow {snow.name} pos={snow.transform.localPosition:F3} rot={snow.transform.localEulerAngles:F3} scale={snow.transform.localScale:F3} mesh={snow.GetComponent<MeshFilter>().sharedMesh.bounds} local={snow.localBounds} world={snow.bounds}");
    // Vanilla WearNTear retains its own snow surface in headless mode.
    if(!box || box.size.x<1.7f || trough.GetComponentsInChildren<Renderer>(true).Any(r=>r!=snow && r!=wear.m_snowWorn && r!=wear.m_snowBroken) ||
       trough.GetComponent("FeedBarrelDisplay") || !trough.GetComponent<Container>())
        throw new Exception("Feed Barrel physics-only template failed");
    log("PASS Feed Barrel headless body "+box.size);
    var player=Player.m_localPlayer;
    var orb = ObjectDB.instance.GetItemPrefab("FLG_TamingOrb");
    bool same=orb && ZNetScene.instance.GetPrefab("FLG_TamingOrb")==orb;
    var item = orb.GetComponent<ItemDrop>();
    var physics=orb.GetComponentInChildren<SphereCollider>(true);
    log($"Device={SystemInfo.graphicsDeviceType} registry={same} graphics={orb.GetComponentsInChildren<Renderer>(true).Length} collider={physics.radius} icon={item.m_itemData.GetIcon()?.name} view={orb.GetComponent<ZNetView>().m_persistent}");
    if(!same||orb.GetComponentsInChildren<Renderer>(true).Length!=0||!orb.GetComponent<ZNetView>().m_persistent||!orb.GetComponent<ZSyncTransform>()||!orb.GetComponent<Floating>()||!orb.GetComponent<Rigidbody>()||!item.m_itemData.GetIcon())throw new Exception("body-only template failed");
    var inv=player.GetInventory();
    inv.AddItem(orb,1);
    var data = inv.GetAllItems().Single(i=>i.m_dropPrefab==orb);
    data.m_customData["flg.tame.orbId"]="a70d1895a5444b688488dab681739acd";
    if (!player.DropItem(inv,data,1))throw new Exception("drop");
    var drop=Object.FindObjectsByType<ItemDrop>(FindObjectsSortMode.None).Single(d=>d.gameObject.name.StartsWith("FLG_TamingOrb"));
    yield return new WaitForSeconds(.52f);
    var view=drop.GetComponent<ZNetView>();
    bool zdo=view.IsValid() && view.IsOwner() && view.GetZDO().GetByteArray(ZDOVars.s_itemData)!=null;
    log($"World item ZDO={zdo} persistent={view.m_persistent} variant={drop.m_itemData.m_variant} visual={drop.GetComponentsInChildren<Renderer>(true).Length}");
    if(!zdo||drop.m_itemData.m_variant!=0)throw new Exception("bad zdo");
    drop.Pickup(player);
    yield return new WaitForSeconds(.6f);
    var restored=inv.GetAllItems().Single(i=>i.m_dropPrefab==orb);
    if(drop||restored.m_customData["flg.tame.orbId"]!="a70d1895a5444b688488dab681739acd")throw new Exception("bad pickup");
    log("PASS graphics-free body, registry, persistent ZDO, pickup, identity");
}}
