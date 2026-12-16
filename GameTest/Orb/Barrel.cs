using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

internal static partial class OrbVisual
{
    static IEnumerator CheckBarrel(Action<string> log, Vector3 site)
    {
        void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception(reason);
        }
        var local = Player.m_localPlayer;
        var db = ObjectDB.instance;
        var scene = ZNetScene.instance;
        var prefab = scene.GetPrefab("FLG_FeedBarrel");
        var hammer = db.GetItemPrefab("Hammer").GetComponent<ItemDrop>().m_itemData.m_shared.m_buildPieces;
        Check(prefab && hammer.m_pieces.Count(x => x == prefab) == 1, "Hammer registration");
        Check(scene.GetPrefab("piece_chest_barrel").GetComponent<Container>().m_open, "Vanilla barrel was changed");
        var instance = Object.Instantiate(prefab, site, Quaternion.identity);
        var piece = instance.GetComponent<Piece>();
        piece.SetCreator(local.GetPlayerID(), Splatform.PlatformManager.DistributionPlatform.LocalUser.PlatformUserID);
        var view = instance.GetComponent<ZNetView>();
        var container = instance.GetComponent<Container>();
        var inv = container.GetInventory();
        var body = instance.GetComponentInChildren<MeshRenderer>();
        var box = instance.GetComponentInChildren<BoxCollider>();
        var wear = instance.GetComponent<WearNTear>();
        yield return new WaitForSeconds(1.3f);
        log($"Feed Barrel {site} body={body?.name} material={body?.sharedMaterial?.name} box={box?.size} creator={piece.GetCreator()}");
        Check(body && body.sharedMaterial.shader.isSupported && box && view.IsValid() && view.IsOwner() &&
              wear.m_new == body.gameObject && wear.m_fragmentRoots.Single() == body.gameObject &&
              inv.GetWidth() == 6 && inv.GetHeight() == 2 && piece.m_icon, "Feed Barrel body or inventory");
        Check((piece.GetCenter()-box.bounds.center).sqrMagnitude < .001f, "Barrel center");
        Icon("barrel-icon",piece.m_icon);
        var target = site + Vector3.up * .49f;
        var from = site + new Vector3(-1.48f,1.86f,-2.45f);
        var config = AccessTools.TypeByName("FeedLikeGrandma.FeedLikeGrandmaPlugin");
        BepInEx.Configuration.ConfigEntryBase Entry(string name) =>
            (BepInEx.Configuration.ConfigEntryBase)AccessTools.Field(config, name).GetValue(null);
        var style = Entry("FeedBarrelMaterialStyle");
        var rows = Entry("FeedBarrelContainerRows");
        var savedStyle = style.BoxedValue;
        var savedRows = rows.BoxedValue;
        Shot("barrel-empty",from,target,33);
        if (wear.m_snow)
        {
            var amount = wear.m_snowBuildup;
            wear.m_snowBuildup = .8f;
            wear.UpdateSnowVisual();
            yield return null;
            Check(wear.m_snow.gameObject.activeSelf && body.gameObject.activeSelf, "Snow overlay or trough missing");
            Shot("barrel-snow",from,target,33);
            wear.m_snowBuildup = amount;
            wear.UpdateSnowVisual();
            log("PASS vanilla snow surface enabled and restored");
        }
        void Stock(params string[] rows)
        {
            inv.RemoveAll();
            var source = new Inventory("Feed test",null,1,1);
            for(int i=0;i<12;i++)
            {
                var food = db.GetItemPrefab(rows[rows.Length==3 ? i/4 : i]);
                Check(food && source.AddItem(food,1) && inv.MoveItemToThis(source,source.GetItemAt(0,0),1,i%6,i/6),"Add food "+i);
            }
        }
        Stock("Fish1","RawMeat","Carrot");
        var original = view.GetZDO().GetByteArray(ZDOVars.s_items).ToArray();
        yield return new WaitForSeconds(1.3f);
        var display = instance.transform.Find("FeedDisplay");
        Check(display && display.gameObject.activeInHierarchy, "No display");
        var models = display.Cast<Transform>().ToArray();
        log("Contents "+string.Join(", ",models.Select(t=>t.name)));
        Check(display.GetComponentsInChildren<Component>(true).All(x=>x is Transform || x is MeshRenderer || x is MeshFilter),
            "Non-visual display component");
        Check(instance.GetComponentsInChildren<Collider>(true).Length==1 && !instance.GetComponentInChildren<ItemDrop>(true) &&
            instance.GetComponentsInChildren<ZNetView>(true).Length==1, "Display collider, view or drop");
        Check(inv.NrOfItems()==12 && original.SequenceEqual(view.GetZDO().GetByteArray(ZDOVars.s_items)), "Display changed saved items");
        Shot("barrel-full",from,target,33);
        Shot("barrel-other-side",site+new Vector3(1.76f,1.90f,2.14f),target,34);
        Shot("barrel-front",site+new Vector3(-.94f,1.72f,-2.57f),target,33);
        Shot("barrel-sun",site+new Vector3(1.7f,1.83f,-2.23f),target,34);
        Shot("barrel-overhead",site+new Vector3(0,3.05f,-1.8f),target+Vector3.up*.17f,33);
        Shot("barrel-detail",site+new Vector3(.74f,1.15f,-2.14f),target,35);
        Check(models.Length==12,"Fish, meat and carrot slots");
        for(int i=0;i<models.Length;i++)
        {
            var corners = models[i].GetComponentsInChildren<MeshRenderer>();
            var bounds = corners[0].bounds;
            foreach(var renderer in corners.Skip(1)) bounds.Encapsulate(renderer.bounds);
            if(i%4==0)log($"{models[i].name} size={bounds.size:F3} base={bounds.min.y-site.y:F3} parts={corners.Length}");
            Check(bounds.min.y >= site.y+.765f && bounds.max.y <= site.y+.99f && bounds.size.x <= .32f &&
                  bounds.size.z <= .26f, "Unexpected display bounds: "+models[i].name);
        }
        Stock("Carrot","Mushroom","Blueberries");
        yield return new WaitForSeconds(.8f);
        Shot("barrel-meadow",from,target,33);
        Check(display.childCount==12 && !models[0],"Inventory switch");
        Stock("Barley","Honey","Raspberry","Cloudberry","Mushroom","Carrot","RawMeat","Turnip","Fish1","Blueberries","Onion","LoxMeat");
        yield return new WaitForSeconds(.8f);
        log("Mix "+string.Join(", ",display.Cast<Transform>().Select(t=>t.name)));
        Shot("barrel-mixed",from,target,33);
        Shot("barrel-food",site+new Vector3(1.24f,2.25f,-2.14f),target+Vector3.up*.09f,35);
        Check(display.childCount==12, "Mixed food, including non-attach visuals");
        try
        {
            style.BoxedValue=Enum.Parse(savedStyle.GetType(),"Default");
            rows.BoxedValue=3;
            yield return new WaitForSeconds(.8f);
            Check(body.sharedMaterial.GetFloat("_Spirit")==0 && inv.GetHeight()==3 &&
                prefab.GetComponent<Piece>().m_icon.name.Contains("Plain"),"Live wood or rows");
            Check(inv.AddItem(db.GetItemPrefab("Thistle"),1),"Add thirteenth item");
            yield return new WaitForSeconds(.8f);
            Check(inv.NrOfItems()==13 && display.childCount==12 && !display.Cast<Transform>().Any(t=>t.name.StartsWith("Thistle")),
                "Display cap changed storage or order");
            Shot("barrel-plain",from,target,33);
            Check(inv.RemoveOneItem(inv.GetItemAt(0,0)),"Remove first slot");
            yield return new WaitForSeconds(.85f);
            Check(display.childCount==12 && display.Cast<Transform>().Any(t=>t.name.StartsWith("Thistle")),"Next stack not displayed");
            inv.RemoveAll();
        }
        finally
        {
            style.BoxedValue=savedStyle;
            rows.BoxedValue=savedRows;
        }
        yield return new WaitForSeconds(.7f);
        Check(body.sharedMaterial.GetFloat("_Spirit")==1 && inv.GetHeight()==2, "Restore glowing material and dimensions");
        log("PASS live material and inventory settings, overflow preserved, next stack displayed");
        Place(local,Ground(site.x,site.z-2.2f));
        yield return new WaitForSeconds(.3f);
        var camera=GameCamera.instance.transform;
        camera.position=local.GetEyePoint();
        camera.LookAt(box.bounds.center);
        AccessTools.Method(typeof(Player),"UpdateHover").Invoke(local,null);
        Check(local.GetHoverObject() && local.GetHoverObject().GetComponentInParent<Container>()==container,"Container hover");
        Check(container.Interact(local,false,false),"Interact");
        yield return new WaitForSeconds(.65f);
        Check(container.IsInUse() && InventoryGui.instance.IsContainerOpen() && body.gameObject.activeSelf, "Open inventory");
        InventoryGui.instance.Hide();
        yield return new WaitForSeconds(.65f);
        Check(!container.IsInUse() && body.gameObject.activeSelf, "Close inventory");
        Place(local,Ground(site.x,site.z-4));
        inv.RemoveAll();
        yield return new WaitForSeconds(.7f);
        Check(!display.gameObject.activeInHierarchy,"Still displaying empty inventory");
        inv.AddItem(db.GetItemPrefab("Carrot"),2);
        yield return new WaitForSeconds(.8f);
        var carrot = inv.GetAllItems().Single();
        Check(carrot.m_stack==2 && display.childCount==1 && display.gameObject.activeInHierarchy,"Stack quantity affected display count");
        log($"Carrot stack placed by inventory at {carrot.m_gridPos}, before={carrot.m_stack}");
        log("PASS hammer, flat 12 slots, both directions, mixed models, unchanged ZDO, hover and open/close");
        var boar = Object.Instantiate(scene.GetPrefab("Boar"),Ground(site.x+2.8f,site.z)+Vector3.up*.08f,Quaternion.identity);
        var ai=boar.GetComponent<MonsterAI>();
        var tame=boar.GetComponent<Tameable>();
        boar.GetComponent<Character>().SetTamed(true);
        boar.GetComponent<ZNetView>().GetZDO().Set(ZDOVars.s_tameLastFeeding,0L);
        ai.m_consumeSearchInterval=.5f;
        int consumed=0;
        string ate=null;
        ai.m_onConsumedItem += drop=>{consumed++; ate=drop.m_itemData.m_shared.m_name;};
        log($"Boar hungry={tame.IsHungry()} alert={ai.IsAlerted()} range={ai.m_consumeSearchRange}");
        float deadline=Time.realtimeSinceStartup+22;
        while(consumed==0 && Time.realtimeSinceStartup<deadline) yield return new WaitForSeconds(.1f);
        int remaining=inv.CountItems(carrot.m_shared.m_name);
        log($"Boar consumed={consumed} ate={ate} hungry={tame.IsHungry()} remaining={remaining} pos={boar.transform.position}");
        Check(consumed==1 && ate==carrot.m_shared.m_name && !tame.IsHungry() && remaining==1, "Normal AI feeding");
        yield return new WaitForSeconds(.6f);
        Check(display.childCount==1 && display.gameObject.activeInHierarchy,"Partial stack disappeared");
        Shot("barrel-boar",site+new Vector3(1.95f,1.7f,-3.55f),target+Vector3.right*.72f,38);
        log("PASS hungry tame ate exactly one world drop, partial stack remains visible");
    }
}
