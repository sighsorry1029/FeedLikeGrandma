using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object = UnityEngine.Object;

internal static partial class OrbVisual
{
    internal static IEnumerator CheckHammer(Action<string> log)
    {
        var args = Environment.GetCommandLineArgs();
        var player = Player.m_localPlayer;
        var barrel = ZNetScene.instance.GetPrefab("FLG_FeedBarrel").GetComponent<Piece>();
        var original = ZNetScene.instance.GetPrefab("piece_chest_barrel").GetComponent<Piece>();
        log($"Hammer usage={barrel.m_usage}, category={barrel.m_category}, vanilla={original.m_usage}");
        var cost = string.Join(",", barrel.m_resources.Select(r => r.m_resItem.name + ":" + r.m_amount));
        log("Feed Barrel recipe=" + cost);
        if (cost != "BarrelRings:1,Ectoplasm:3,RoundLog:6,ElderBark:9")
            throw new Exception("Unexpected Feed Barrel recipe");
        AccessTools.Method(typeof(Player), "AddKnownPiece").Invoke(player, new object[] { barrel });
        var hammer = ObjectDB.instance.GetItemPrefab("Hammer");
        var item = hammer.GetComponent<ItemDrop>().m_itemData.Clone();
        item.m_dropPrefab = hammer;
        item.m_durability = item.GetMaxDurability();
        if (!player.GetInventory().AddItem(item) || !player.EquipItem(item) || !player.GetBuildTool())
            throw new Exception("Could not equip Hammer");
        AccessTools.Method(typeof(Player), "UpdateAvailablePiecesList").Invoke(player, null);
        yield return null;
        var ui = Hud.instance.m_buildUi;
        ui.OpenBuildMenu();
        try
        {
            ui.SelectPieceList(0);
            var list = ((List<IPieceList>)AccessTools.Field(typeof(BuildUi), "m_pieceLists").GetValue(ui))[0];
            log("Hammer provider=" + list.GetType().FullName);
            if (args.Contains("-withDataForge") &&
                (list.GetType().FullName != "DataForge.HammerLayoutView" ||
                 !(bool)AccessTools.Field(list.GetType(), "active").GetValue(list)))
                throw new Exception("DataForge layout is not active");

            var rows = (List<BuildUiTagButton>)AccessTools.Field(typeof(BuildUi), "m_tagButtons").GetValue(ui);
            var buttons = (List<BuildUiPieceButton>)AccessTools.Field(typeof(BuildUi), "m_pieceButtons").GetValue(ui);
            var select = AccessTools.Method(typeof(BuildUi), "OnSelectTag");
            var selected = AccessTools.Field(typeof(BuildUi), "m_currentTagId");
            bool ShowsBarrel(int id)
            {
                select.Invoke(ui, new object[] { id });
                int count = buttons.Count(b => b.gameObject.activeInHierarchy && b.Piece == barrel);
                if ((int)selected.GetValue(ui) != id || count > 1)
                    throw new Exception($"Invalid selection or duplicate Feed Barrel for tag {id}");
                return count == 1;
            }
            if (!ShowsBarrel(-1)) throw new Exception("Feed Barrel missing from Show All");
            var tags = rows.Where(r => ShowsBarrel(r.m_tagId))
                .Select(r => r.m_displayName.Replace("$tag_", "")).OrderBy(t => t, StringComparer.Ordinal).ToArray();
            log("Feed Barrel tags=" + string.Join(",", tags));
            var expected = args[Array.IndexOf(args, "-barrelTags") + 1];
            if (!tags.SequenceEqual(expected.Split(',').OrderBy(t => t, StringComparer.Ordinal)))
                throw new Exception("Expected Feed Barrel tags " + expected);
        }
        finally { ui.Close(); }
    }

    static IEnumerator CheckBarrel(Action<string> log, Vector3 site)
    {
        void Check(bool ok, string reason)
        {
            if (!ok) throw new Exception(reason);
        }
        var args = Environment.GetCommandLineArgs();
        var db = ObjectDB.instance;
        if (args.Contains("-withItemDataManager"))
        {
            // Some hosts defer patch registration until the first item data lookup.
            var extensions = AccessTools.TypeByName("ItemDataManager.ItemExtensions");
            var data = AccessTools.DeclaredMethod(extensions, "Data", new[] { typeof(ItemDrop.ItemData) });
            var sample = db.GetItemPrefab("Carrot").GetComponent<ItemDrop>().m_itemData.Clone();
            Check(data.Invoke(null, new object[] { sample }) != null, "ItemDataManager lookup failed");
            log("ItemDataManager first lookup in " + extensions.Assembly.GetName().Name);
        }
        var patches = Harmony.GetPatchInfo(AccessTools.DeclaredMethod(typeof(ItemDrop), "AutoStackItems", Type.EmptyTypes));
        Check(patches != null && patches.Transpilers.Count(p => p.owner == "sighsorry.FeedLikeGrandma.FeedBarrelDrops") == 1,
            "Missing Feed Barrel drop protection");
        if (args.Contains("-withNpcGoesLive"))
            Check(patches.Prefixes.Count(p => p.owner == "sighsorry.NPCGoesLive" &&
                p.PatchMethod.DeclaringType.Name == "NpcWorkOutputAutoStack") == 1, "Missing NPC output guard");
        if (args.Contains("-withItemDataManager"))
            Check(patches.Transpilers.Any(p => p.owner == "org.bepinex.helpers.ItemDataManager" &&
                p.PatchMethod.Name == "HandleAutostackableItems"), "Missing ItemDataManager stack policy");
        log("AutoStackItems owners " + string.Join(", ", patches.Owners));
        var local = Player.m_localPlayer;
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
        Check(view.m_persistent && view.m_type == ZDO.ObjectType.Solid &&
              view.GetZDO().GetPrefab() == "FLG_FeedBarrel".GetStableHashCode() &&
              container.m_checkGuardStone && container.m_privacy == Container.PrivacySetting.Public &&
              container.m_bkg && container.m_bkg.name == "chest_blue_bkg", "Persistence or access settings");
        Check(wear.m_health == 200 && !wear.m_noRoofWear && !wear.m_supports && wear.m_snow &&
              wear.m_materialType == WearNTear.MaterialType.Iron && piece.m_craftingStation &&
              piece.m_craftingStation.name == "piece_workbench" && piece.m_enabled &&
              piece.m_noInWater && piece.m_noClipping && piece.m_notOnTiltingSurface, "Placement, station or wear");
        var effects = new[] {piece.m_placeEffect, container.m_openEffects, container.m_closeEffects, wear.m_hitEffect, wear.m_destroyedEffect};
        Check(effects.SelectMany(list => list.m_effectPrefabs).Select(e => e.m_prefab.name).SequenceEqual(new[] {
            "vfx_Place_chest","sfx_build_hammer_wood","sfx_chest_open","sfx_chest_close","vfx_SawDust","vfx_SawDust","sfx_wood_destroyed"
        }), "Missing shared effects");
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
        var end = site + new Vector3(2.65f,1.13f,-.36f);
        Shot("barrel-end",end,site+new Vector3(.58f,.46f,0),36);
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
            log("PASS snow surface enabled and restored");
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
        var previous = System.IO.Path.Combine(output, "previous-items.dat");
        if (System.IO.File.Exists(previous))
        {
            var bytes = System.IO.File.ReadAllBytes(previous);
            view.GetZDO().Set(ZDOVars.s_items, bytes);
            Check((bool)AccessTools.Method(typeof(Container),"Load").Invoke(container,null), "Load saved items");
            var foods = new[] { "Fish1", "RawMeat", "Carrot" };
            for(int i=0;i<12;i++)
            {
                var stack = inv.GetItemAt(i%6,i/6);
                Check(stack?.m_dropPrefab.name == foods[i/4] && stack.m_stack == 1, "Saved stack " + i);
            }
            Check(bytes.SequenceEqual(view.GetZDO().GetByteArray(ZDOVars.s_items)), "Restore rewrote saved data");
            log("PASS restored all 12 saved slots from previous build");
        }
        else Stock("Fish1","RawMeat","Carrot");
        var original = view.GetZDO().GetByteArray(ZDOVars.s_items).ToArray();
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(output, "barrel-items.dat"), original);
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
        Shot("barrel-end-full",site+new Vector3(-2.62f,1.69f,.57f),site+new Vector3(-.36f,.48f,0),35);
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
            Shot("barrel-end-plain",end,site+new Vector3(.58f,.46f,0),36);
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

        var before = new HashSet<ItemDrop>(Object.FindObjectsByType<ItemDrop>(FindObjectsSortMode.None));
        wear.Remove();
        yield return new WaitForSeconds(.35f);
        var returned = Object.FindObjectsByType<ItemDrop>(FindObjectsSortMode.None)
            .Where(d => !before.Contains(d) && Vector3.Distance(site,d.transform.position) < 3)
            .GroupBy(d => Utils.GetPrefabName(d.gameObject))
            .ToDictionary(g => g.Key, g => g.Sum(d => d.m_itemData.m_stack));
        log("Removed barrel dropped " + string.Join(", ", returned.Select(d => d.Key + "=" + d.Value)));
        Check(!instance && returned.Count == 5 && returned["Carrot"] == 1 && returned["BarrelRings"] == 1 &&
              returned["RoundLog"] == 6 && returned["ElderBark"] == 9 && returned["Ectoplasm"] == 3,
              "Contents or build cost not returned once");
    }
}
