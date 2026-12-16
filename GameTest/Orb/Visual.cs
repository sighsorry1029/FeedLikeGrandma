using System;
using System.Collections;
using System.Linq;
using HarmonyLib;
using UnityEngine;
using Object=UnityEngine.Object;

internal static partial class OrbVisual
{
    static readonly int Terrain=LayerMask.GetMask("terrain");
    static readonly System.Reflection.FieldInfo AirAltitude=AccessTools.Field(typeof(Character),"m_maxAirAltitude");
    static bool Ready(float x,float z)=>Physics.Raycast(new Vector3(x,110,z),Vector3.down,out var hit,120f,Terrain,QueryTriggerInteraction.Ignore) && hit.point.y>=31;
    internal static Vector3 Ground(float x,float z)
    {
        if(!Physics.Raycast(new Vector3(x,110f,z),Vector3.down,out var hit,120f,Terrain,QueryTriggerInteraction.Ignore) || hit.point.y<31f)
            throw new InvalidOperationException("Test meadow not loaded");
        return hit.point;
    }

    internal static void Place(Player player,Vector3 p)
    {
        p.y+=.08f;
        var body=player.GetComponent<Rigidbody>();
        body.position=p;
        player.transform.position=p;
        body.linearVelocity=Vector3.zero;
        AirAltitude.SetValue(player,p.y);
        Physics.SyncTransforms();
    }
    static Camera cam;
    static RenderTexture rt;
    static Texture2D png;
    static string output;
    static void Shot(string name, Vector3 from, Vector3 target,float field=38)
    {
        cam.transform.position=from;
        cam.transform.LookAt(target);
        cam.fieldOfView=field;
        cam.Render();
        var old=RenderTexture.active;
        RenderTexture.active=rt;
        png.ReadPixels(new Rect(0,0,rt.width,rt.height),0,0);
        png.Apply();
        RenderTexture.active=old;
        if(name.StartsWith("film")) System.IO.File.WriteAllBytes(System.IO.Path.Combine(output,name+".jpg"),png.EncodeToJPG(97));
        else System.IO.File.WriteAllBytes(System.IO.Path.Combine(output,name+".png"),png.EncodeToPNG());
    }
    static void Icon(string name,Sprite s)
    {
        System.IO.File.WriteAllBytes(System.IO.Path.Combine(output,name+".png"),s.texture.EncodeToPNG());
    }
    static void HudShot(Action<string> log,string name,ItemDrop.ItemData item,Sprite expected)
    {
        var bar=Object.FindFirstObjectByType<HotkeyBar>();
        if(!bar){log("No active HUD");return;}
        var index=item.m_gridPos.x;
        var elements=(IList)AccessTools.Field(typeof(HotkeyBar),"m_elements").GetValue(bar);
        log("HUD slot="+item.m_gridPos+" elements="+elements.Count);
        if(index>=elements.Count)return;
        var pic=(UnityEngine.UI.Image)AccessTools.Field(elements[index].GetType(),"m_icon").GetValue(elements[index]);
        log("HUD "+name+" expected="+(pic.sprite==expected)+" enabled="+pic.isActiveAndEnabled+" texture="+pic.sprite?.texture?.name);
        var canvas=bar.GetComponentInParent<Canvas>().rootCanvas;
        var mode=canvas.renderMode;
        var prev=canvas.worldCamera;
        var plane=canvas.planeDistance;
        var camera=prev;
        if(!camera || mode==RenderMode.ScreenSpaceOverlay){
            camera=new GameObject("Offscreen HUD").AddComponent<Camera>();
            camera.enabled=false;camera.orthographic=true;camera.orthographicSize=rt.height/2;
            camera.cullingMask=1<<bar.gameObject.layer;
            canvas.renderMode=RenderMode.ScreenSpaceCamera;
            canvas.worldCamera=camera;canvas.planeDistance=10;
        }
        var target=camera.targetTexture;
        var old=RenderTexture.active;
        var flags=camera.clearFlags;
        var bg=camera.backgroundColor;
        try {
            camera.targetTexture=rt;
            camera.clearFlags=CameraClearFlags.SolidColor;
            camera.backgroundColor=new Color(.145f,.122f,.10f);
            Canvas.ForceUpdateCanvases();
            camera.Render();
            RenderTexture.active=rt;
            var pos=camera.WorldToScreenPoint(pic.transform.position);
            log("HUD "+mode+" "+camera.name+" screen="+pos);
            var strip=new Texture2D(246,110,TextureFormat.RGB24,false);
            strip.ReadPixels(new Rect(Mathf.Clamp(Mathf.RoundToInt(pos.x)-154,0,rt.width-246),Mathf.Clamp(Mathf.RoundToInt(pos.y)-55,0,rt.height-110),246,110),0,0);
            strip.Apply();
            System.IO.File.WriteAllBytes(System.IO.Path.Combine(output,name+".png"),strip.EncodeToPNG());
            Object.Destroy(strip);
        }finally{
            RenderTexture.active=old;
            camera.targetTexture=target;camera.clearFlags=flags;camera.backgroundColor=bg;
            canvas.worldCamera=prev;canvas.planeDistance=plane;canvas.renderMode=mode;
            if(camera!=prev)Object.Destroy(camera.gameObject);
        }
    }
    // Let the game select the target so we can check the HUD and Orb ranges independently.
    static IEnumerator CheckRange(Player player, GameObject wolf, ItemDrop.ItemData item, Action<string> log)
    {
        var actor=wolf.GetComponent<Character>();
        var tame=wolf.GetComponent<Tameable>();
        var camera=GameCamera.instance.transform;
        var hover=AccessTools.Method(typeof(Player),"UpdateHover");
        var crosshair=AccessTools.Method(typeof(Hud),"UpdateCrosshair");
        var crouch=AccessTools.Method(typeof(Player),"SetCrouch");
        var origin=wolf.transform.position;
        var ai=actor.GetComponent<BaseAI>();
        ai.enabled=false;
        wolf.GetComponent<ZNetView>().GetZDO().Set(ZDOVars.s_tameTimeLeft,tame.m_tamingTime*.5f);
        void Aim(Character target,float distance,bool bySurface)
        {
            var eye=player.GetEyePoint();
            var col=target.GetCollider();
            target.transform.position=player.transform.position+Vector3.forward*distance;
            Physics.SyncTransforms();
            if(bySurface)
            {
                target.transform.position+=eye+Vector3.forward*(distance+col.bounds.extents.z)-col.bounds.center;
                Physics.SyncTransforms();
            }
            camera.position=eye;
            camera.LookAt(col.bounds.center);
            if(bySurface && col.Raycast(new Ray(eye,camera.forward),out var hit,10f))
            {
                target.transform.position+=camera.forward*(distance-hit.distance);
                Physics.SyncTransforms();
            }
            hover.Invoke(player,null);
            crosshair.Invoke(Hud.instance,new object[]{player,0f});
        }
        void Check(Character target,float distance,bool interact,bool icons,params string[] expected)
        {
            Aim(target,distance,true);
            var text=Hud.instance.m_hoverName.text;
            bool rows=Hud.instance.m_rootObject.transform.Find("FeedLikeGrandmaHoverIcons").gameObject.activeSelf;
            log($"Aim {distance:F2}m target={target.name} crouch={player.IsCrouching()} creature={player.GetHoverCreature()==target} interact={!!player.GetHoverObject()} food={rows} text={text.Replace('\n',' ')}");
            if(player.GetHoverCreature()!=target || !!player.GetHoverObject()!=interact ||
               rows!=icons || expected.Any(part=>!text.Contains(part)) || (!interact && !string.IsNullOrEmpty(text)))
                throw new Exception("Unexpected hover at "+distance);
        }
        Check(actor,3.45f,true,false,"50%");
        Check(actor,3.55f,false,false);
        crouch.Invoke(player,new object[]{true});
        yield return new WaitForSeconds(.85f);
        Check(actor,3.45f,true,true,"50%");
        Check(actor,3.55f,false,false);
        actor.SetTamed(true);
        Check(actor,3.45f,true,true,"0:00 /","1->2");
        Check(actor,3.55f,false,false);
        Check(actor,4.95f,false,false);
        Aim(actor,5.1f,false);
        if(player.GetHoverCreature()!=actor || player.GetHoverObject())
            throw new Exception("Expected a visible wolf beyond capture range");
        player.UseHotbarItem(item.m_gridPos.x+1);
        if(item.m_customData.ContainsKey("flg.tame.pending") || item.m_customData.ContainsKey("flg.tame.payload"))
            throw new Exception("Capture beyond 5m");
        var cub=Object.Instantiate(wolf.GetComponent<Procreation>().m_offspring,origin,Quaternion.identity);
        var young=cub.GetComponent<Character>();
        young.SetTamed(true);
        yield return null; // Growup.Start binds its ZNetView before the first normal hover.
        Check(young,3.45f,true,true,$"/{cub.GetComponent<Growup>().m_growTime:0}");
        Check(young,3.55f,false,false);
        ZNetScene.instance.Destroy(cub);
        crouch.Invoke(player,new object[]{false});
        wolf.transform.position=origin;
        Physics.SyncTransforms();
        yield return new WaitForSeconds(.4f);
        log("PASS native hover range for taming, growth, fed, level and food icons, far capture rejection");
    }
    internal static IEnumerator Run(Action<string> log,string directory,bool barrel=false)
    {
        var local=Player.m_localPlayer;
        var input=local.GetComponent<PlayerController>();
        if(input)input.enabled=false;
        output=System.IO.Directory.CreateDirectory(directory).FullName;
        foreach(float x in new float[]{-216f,-251.56f})
        {
            float deadline=Time.realtimeSinceStartup+22;
            while(!Ready(x,12.15f) && Time.realtimeSinceStartup<deadline)yield return new WaitForSeconds(.2f);
            Place(local,Ground(x,12.15f));
            yield return new WaitForSeconds(1.25f);
        }
        float limit=Time.realtimeSinceStartup+24;
        while((!Ready(-262,28) || !Ready(-262,18.6f)) && Time.realtimeSinceStartup<limit)yield return new WaitForSeconds(.2f);
        yield return new WaitForSeconds(1f);
        var site=Ground(-262,28);
        var grass=ClutterSystem.instance;
        if(grass){
            foreach(var g in grass.m_clutter){
                if((g.m_biome & Heightmap.Biome.Meadows)!=0 && g.m_instanced){
                    g.m_scaleMin*=.48f;g.m_scaleMax*=.48f;
                }
            }
            grass.ResetGrass(site,28);
        }
        Place(local, Ground(-262,24.2f));
        yield return new WaitForSeconds(1f);
        foreach(var bird in Object.FindObjectsByType<Raven>(FindObjectsSortMode.None))if(bird)bird.gameObject.SetActive(false);
        cam=new GameObject("Test world orb camera").AddComponent<Camera>();
        if(Camera.main && Camera.main!=cam)cam.CopyFrom(Camera.main);
        cam.enabled=false;
        cam.cullingMask=~LayerMask.GetMask("UI","UI_inventory","UI_priority","map","map0","map1");
        cam.nearClipPlane=.06f;
        cam.farClipPlane=280f;
        cam.allowHDR=false;
        cam.useOcclusionCulling=false;
        cam.clearFlags=CameraClearFlags.Skybox;
        rt=new RenderTexture(1600,900,24,RenderTextureFormat.ARGB32) {antiAliasing=4};
        png=new Texture2D(rt.width,rt.height,TextureFormat.RGB24,false);
        cam.targetTexture=rt;
        cam.aspect=16f/9f;
        if(barrel){yield return CheckBarrel(log,site);yield break;}
        var db=ObjectDB.instance;
        var prefab=db.GetItemPrefab("FLG_TamingOrb");
        foreach(string material in new[]{"Chitin","Ectoplasm","DragonTear","FLG_TamingOrb"}){
            var src=db.GetItemPrefab(material);
            if(!src){log("Missing "+material);continue;}
            foreach(var m in src.GetComponentsInChildren<MeshRenderer>(true)){
                var f=m.GetComponent<MeshFilter>();
                log($"{src.name}/{m.name} mesh={f.sharedMesh.name} mat={m.sharedMaterial.name} shader={m.sharedMaterial.shader.name} scale={m.transform.localScale} local center={f.sharedMesh.bounds.center:F3} tex={m.sharedMaterial.mainTexture?.name} active={m.enabled}");
            }
        }
        if(!prefab)throw new Exception("missing orb");
        var mid=site+Vector3.up*.4f;
        var inv=local.GetInventory();
        inv.AddItem(prefab,1); inv.AddItem(prefab,1);
        var orbs=inv.GetAllItems().Where(i=>i.m_dropPrefab && i.m_dropPrefab.name=="FLG_TamingOrb").ToArray();
        for(int i=0;i<2;i++){
            if(inv.GetItemAt(i,0)==null)orbs[i].m_gridPos=new Vector2i(i,0);
        }
        var item=orbs[1];
        yield return new WaitForSeconds(.25f);
        var empty=item.GetIcon();
        log("Empty icon "+empty.texture.name+" "+empty.texture.width+" readable="+empty.texture.isReadable);
        Icon("empty",empty);
        HudShot(log,"hud-empty",item,empty);
        var wolf=Object.Instantiate(ZNetScene.instance.GetPrefab("Wolf"),Ground(-260.66f,28.10f)+Vector3.up*.12f,Quaternion.Euler(0,-143,0));
        yield return CheckRange(local,wolf,item,log);
        log("Wolf tamed="+wolf.GetComponent<Character>().IsTamed()+" distance="+Vector3.Distance(local.transform.position,wolf.transform.position));
        Shot("pair",mid+new Vector3(.46f,.66f,-3.12f),mid+new Vector3(.72f,.33f,0),37);
        Shot("with-wolf",mid+new Vector3(.46f,.38f,-2.61f),mid+new Vector3(.63f,.26f,0),39);
        Shot("profile",mid+new Vector3(-.12f,.58f,-2.50f),mid+new Vector3(.66f,.24f,0),37);
        Shot("pair2",mid+new Vector3(.84f,.45f,2.1f),mid+new Vector3(.63f,-.1f,0),35);
        var aim=GameCamera.instance.transform;
        aim.position=local.GetEyePoint();
        aim.LookAt(wolf.GetComponent<Character>().GetCollider().bounds.center);
        AccessTools.Method(typeof(Player),"UpdateHover").Invoke(local,null);
        if(local.GetHoverObject() || local.GetHoverCreature()!=wolf.GetComponent<Character>())
            throw new Exception("Need a wolf beyond normal interaction range");
        local.UseHotbarItem(item.m_gridPos.x+1);
        log("Hotbar capture without vanilla interaction");
        bool Has(string key)=>item.m_customData!=null && item.m_customData.ContainsKey("flg.tame."+key);
        string Keys()=>string.Join(",",item.m_customData.Keys);
        float until=Time.realtimeSinceStartup+6;
        while((!Has("payload")||Has("pending")||wolf) && Time.realtimeSinceStartup<until)yield return null;
        yield return new WaitForSeconds(.4f);
        var filled=item.GetIcon();
        Icon("wolf",filled);
        var a=empty.texture.GetPixels32();
        var b=filled.texture.GetPixels32();
        int diffEdge=0, diffCenter=0;
        for(int j=0;j<128;j++)for(int i=0;i<128;i++){
            int idx=j*128+i;
            if(a[idx].Equals(b[idx]))continue;
            if(j<14||j>=114||i<14||i>=114)diffEdge++;
            else diffCenter++;
        }
        log("Sprite rect="+empty.rect.ToString("F5")+" textureRect="+empty.textureRect.ToString("F5")+" outer changes="+diffEdge+" center changes="+diffCenter);
        if(diffEdge!=0||diffCenter<100)throw new Exception("Invalid composite");
        HudShot(log,"hud-wolf",item,filled);
        log($"CAPTURE keys={Keys()} changed={filled!=empty} variant={item.m_variant} removed={!wolf} [{filled.texture.name}]");
        if(!Has("payload")||Has("pending")||wolf)throw new Exception("Capture failed");
        var originalPayload=item.m_customData["flg.tame.payload"];
        if(!local.DropItem(inv,orbs[0],1)||!local.DropItem(inv,item,1))throw new Exception("Drop failed");
        var drops=Object.FindObjectsByType<ItemDrop>(FindObjectsSortMode.None).Where(d=>d.gameObject.name.StartsWith("FLG_TamingOrb")).ToArray();
        log("Real world drops="+drops.Length);
        var solid=drops.Single(d=>d.m_itemData.m_customData.ContainsKey("flg.tame.payload"));
        var clear=drops.Single(d=>!d.m_itemData.m_customData.ContainsKey("flg.tame.payload"));
        void Arrange(ItemDrop drop,float x,float yaw){
           var body=drop.GetComponent<Rigidbody>();
           body.linearVelocity=Vector3.zero; body.angularVelocity=Vector3.zero;
           body.position=Ground(x,28)+Vector3.up*.38f;
           body.rotation=Quaternion.Euler(0,yaw,0);
           drop.transform.SetPositionAndRotation(body.position,body.rotation);
        }
        Arrange(clear,-262.46f,0);
        Arrange(solid,-261.54f,180);
        local.SetLookDir(Vector3.forward);
        local.FaceLookDirection();
        Physics.SyncTransforms();
        yield return new WaitForSeconds(1.6f);
        var obj=solid.gameObject;
        var pivot=obj.transform.Find("attach/model");
        var core=pivot.Find("Core");
        var inner=pivot.Find("InnerRing");
        var outer=pivot.Find("OuterRing");
        var hull=obj.transform.Find("Physics");
        var spirit=pivot.Find("Contents").GetComponent<MeshRenderer>();
        var blankPivot=clear.transform.Find("attach/model");
        var blankCore=blankPivot.Find("Core");
        var blankHull=clear.transform.Find("Physics");
        var blankSpirit=blankPivot.Find("Contents").GetComponent<MeshRenderer>();
        var col=hull.GetComponent<SphereCollider>();
        var lod=obj.GetComponent<LODGroup>().GetLODs()[0].renderers;
        bool lodOk=lod.Contains(spirit) && new[]{core,inner,outer}.All(t=>lod.Contains(t.GetComponent<MeshRenderer>()));
        log($"Drop at {site} active={obj.activeInHierarchy} collider={col.radius*hull.lossyScale.x} LOD={lodOk} core={core.position} anchor={hull.position} ground={Ground(hull.position.x,hull.position.z)}");
        mid=(hull.position+blankHull.position)*.5f+Vector3.up*.1f;
        cam.transform.position=mid+new Vector3(.02f,.30f,-1.88f);
        cam.transform.LookAt(mid);
        cam.fieldOfView=33;
        cam.enabled=true;
        yield return new WaitForSeconds(.8f);
        Mesh Contents()=>spirit.GetComponent<MeshFilter>().sharedMesh;
        Material Gel()=>core.GetComponent<MeshRenderer>().sharedMaterial;
        var model=Contents();
        var emptyGel=blankCore.GetComponent<MeshRenderer>().sharedMaterial;
        log($"Active={spirit.enabled} emptyActive={blankSpirit.enabled} mesh={model?.name} shader={Gel().shader.name} support={Gel().shader.isSupported} scale={spirit.transform.lossyScale.x} material={spirit.sharedMaterial.name}");
        var innerMesh=inner.GetComponent<MeshFilter>().sharedMesh;
        var outerMesh=outer.GetComponent<MeshFilter>().sharedMesh;
        float Radius(Transform t) => t.GetComponent<MeshFilter>().sharedMesh.bounds.extents.x * t.lossyScale.x;
        log($"Shared mesh={innerMesh==outerMesh}, globe radius={Radius(core):F5}, halo1={Radius(inner):F5}, halo2={Radius(outer):F5} mat={emptyGel.name} + {Gel().name}");
        if(innerMesh!=outerMesh || Radius(inner)<=Radius(core) || Radius(outer)<=Radius(inner) ||
           !Gel().shader.isSupported || Gel()==emptyGel || Mathf.Abs(col.radius*hull.lossyScale.x-.35f)>.001f)
            throw new Exception("Unexpected ring geometry, glass material or collision radius");
        Shot("together",mid+new Vector3(.02f,.30f,-1.88f),mid,33);
        Shot("front-shot", core.position+new Vector3(.03f,.19f,-1.48f),core.position,36);
        Shot("back-shot",core.position+new Vector3(.04f,.27f,1.49f),core.position,36);
        Shot("both-sides",core.position+new Vector3(1.52f,.30f,-.04f),core.position,36);
        Shot("diagonal",core.position+new Vector3(1.26f,.57f,-.73f),core.position,36);
        Shot("top-side",core.position+new Vector3(1.07f,1.07f,.035f),core.position,36);
        Shot("close",core.position+new Vector3(.27f,.2f,-1.39f),core.position,35);
        Shot("side",core.position+new Vector3(1.23f,.36f,-.51f),core.position,38);
        Shot("shade",core.position+new Vector3(.40f,.34f,1.35f),core.position,36);
        Shot("wide",mid+new Vector3(.1f,1.34f,-2.78f),mid,40);
        float lo=5,hi=-1,lo2=5,hi2=-1,phase=0,drift=0,maxSeparation=0;
        var fixedCenter=col.bounds.center;
        Time.captureFramerate=30;
        yield return null;
        var coreStart=core.localRotation;
        var innerStart=inner.localRotation;
        var outerStart=outer.localRotation;
        float startTime=Time.time;
        for(int j=0;j<=300;j++){
            if(CreatureWorld.CaptureRequested){
                float ease=Mathf.SmoothStep(0,1,Mathf.Clamp01((j/300f-.065f)/.87f));
                float arc=ease*Mathf.PI;
                var focus=hull.position+Vector3.up*.29f;
                var from=focus+new Vector3(Mathf.Sin(arc)*1.95f,.28f+.20f*Mathf.Sin(arc),-1.95f*Mathf.Cos(arc));
                Shot("film"+j.ToString("000"),from,focus,36);
            }
            if(j==30 || j==90 || j==180 || j==270 || j==300){
                float elapsed=Time.time-startTime;
                float coreAngle=Quaternion.Angle(coreStart,core.localRotation);
                float innerAngle=Quaternion.Angle(innerStart,inner.localRotation);
                float outerAngle=Quaternion.Angle(outerStart,outer.localRotation);
                log($"t={elapsed:F2} angles core={coreAngle:F2}, inner={innerAngle:F2}, outer={outerAngle:F2} up={pivot.up.y}");
                bool SpeedOK(float observed,float speed) => Mathf.Abs(observed-Mathf.Abs(Mathf.DeltaAngle(0f,speed*elapsed)))<.5f;
                if(!SpeedOK(coreAngle,24f) || !SpeedOK(innerAngle,60f) || !SpeedOK(outerAngle,40f) || pivot.up.y<.999f)
                    throw new Exception("Orb rotation speed or orientation");
            }
            var a1=core.position-hull.position;
            var a2=blankCore.position-blankHull.position;
            lo=Mathf.Min(lo,a1.y); hi=Mathf.Max(hi,a1.y);
            lo2=Mathf.Min(lo2,a2.y); hi2=Mathf.Max(hi2,a2.y);
            phase=Mathf.Max(phase,Mathf.Abs(a1.y-a2.y));
            drift=Mathf.Max(drift,Vector3.Distance(fixedCenter,col.bounds.center));
            maxSeparation=Mathf.Max(maxSeparation,Vector3.Distance(inner.position,core.position)+Vector3.Distance(outer.position,core.position)+Vector3.Distance(spirit.transform.position,core.position)+Mathf.Abs(a1.x)+Mathf.Abs(a1.z));
            yield return null;
        }
        Time.captureFramerate=0;
        log($"Travel(m) wolf={lo:F5}..{hi:F5}, empty={lo2:F5}..{hi2:F5}, phase difference(max m)={phase:F5}, collider movement={drift:F6}, inner separation={maxSeparation:F6}");
        log("Orb controller count="+obj.GetComponents<MonoBehaviour>().Count(m=>m&&m.GetType().Name=="TamingOrbDropVisual")+" ZNetView count="+obj.GetComponentsInChildren<ZNetView>(true).Length);
        if(!spirit.enabled||!model||!model.name.Contains("Miniature")||blankSpirit.enabled||!lodOk||lo>.241||lo2>.241||lo<.239||lo2<.239||hi<.339||hi2<.339||hi>.341||hi2>.341||maxSeparation>.001||drift>.002)throw new Exception("Visual failed");
        if(solid.m_itemData.m_customData["flg.tame.payload"]!=originalPayload||solid.m_itemData.m_variant!=0||clear.m_itemData.m_variant!=0) throw new Exception("Drop state changed");
        if(Character.GetAllCharacters().Any(w=>w&&w.name.StartsWith("Wolf")&&w.IsTamed()))throw new Exception("Unexpected world creature");
        var view=solid.GetComponent<ZNetView>();
        var zdo=view.GetZDO();
        var saved=zdo.GetByteArray(ZDOVars.s_itemData);
        var liveData=solid.m_itemData;
        var registry=(System.Collections.Generic.Dictionary<int,GameObject>)AccessTools.Field(typeof(ZNetScene),"m_namedPrefabs").GetValue(ZNetScene.instance);
        var storage=new GameObject("Offline tests");
        storage.SetActive(false);
        var ids=new System.Collections.Generic.List<string>{"Boar","Lox","Hen","Chicken","Asksvin","Wolf_cub"};
#if TEST_HARE
        var custom=new GameObject("MH_SnowPugilist_Test");custom.transform.SetParent(storage.transform,false);
        custom.AddComponent<Character>();
        var rig=MonsterHare.HareRig.Create(custom.transform,ZNetScene.instance.GetPrefab("Hare"));
        var guard=MonsterHare.HarePose.Guard;
        guard.Flip=0;
        rig.Apply(guard);
        registry.Add(custom.name.GetStableHashCode(),custom);
        ids.Add(custom.name);
#else
        log("SKIP optional MonsterHare fixture (HareRig.cs or HareMesh.cs absent)");
#endif
        var fallback=Object.Instantiate(ZNetScene.instance.GetPrefab("Wolf"),storage.transform,false);
        fallback.name="FLG_TestUnreadable";
        var extra=new GameObject("Test inaccessible accessory");
        extra.transform.SetParent(fallback.transform,false);
        var inaccessible=new Mesh(); inaccessible.vertices=new[]{Vector3.zero,Vector3.up*.002f,Vector3.right*.002f};inaccessible.triangles=new[]{0,1,2};inaccessible.UploadMeshData(true);
        extra.AddComponent<MeshFilter>().sharedMesh=inaccessible;extra.AddComponent<MeshRenderer>().sharedMaterial=fallback.GetComponentInChildren<SkinnedMeshRenderer>(true).sharedMaterial;
        registry.Add(fallback.name.GetStableHashCode(),fallback);
        var payloadType=AccessTools.Inner(AccessTools.TypeByName("FeedLikeGrandma.TamingOrbSystem"),"CapturedTamePayload");
        void VisualOnly(ZDO zd,string id){
            var p=Activator.CreateInstance(payloadType,true);
            AccessTools.Property(payloadType,"Prefab").SetValue(p,id);
            var visual=liveData.Clone();
            visual.m_customData["flg.tame.payload"]=(string)AccessTools.Method(payloadType,"Serialize").Invoke(p,null);
            ItemDrop.SaveToZDO(visual,zd);
        }
        int failed=0;
        ids.Add(fallback.name);
        foreach(string id in ids){
            VisualOnly(zdo,id);
            yield return new WaitForSeconds(.62f);
            var selected=Contents();
            log($"TEST {id} active={spirit.enabled} mesh={selected.name} verts={selected.vertexCount} subs={selected.subMeshCount} size={spirit.bounds.size:F3} mat={string.Join(",",spirit.sharedMaterials.Select(m=>m.name))} shell={Gel().name}");
            bool isPortrait=spirit.sharedMaterial.shader.name=="FeedLikeGrandma/OrbSpirit";
            if(!spirit.enabled || (id==fallback.name ? !isPortrait : !selected.name.Contains("Miniature"))) failed++;
            Shot(id,core.position+new Vector3(.04f,.22f,-1.39f),core.position,36);
        }
#if TEST_HARE
        registry.Remove(custom.name.GetStableHashCode());
#endif
        registry.Remove(fallback.name.GetStableHashCode());
        zdo.Set(ZDOVars.s_itemData,saved);
        yield return new WaitForSeconds(.65f);
        var other=clear.GetComponent<ZNetView>().GetZDO();var savedBlank=other.GetByteArray(ZDOVars.s_itemData);
        VisualOnly(other,"Wolf");
        yield return new WaitForSeconds(.65f);
        bool shared=blankSpirit.enabled && blankSpirit.GetComponent<MeshFilter>().sharedMesh==model && Contents()==model;
        other.Set(ZDOVars.s_itemData,savedBlank);
        yield return new WaitForSeconds(.65f);
        log("Reused Wolf mesh="+shared+" other cleared="+!blankSpirit.enabled+" wolf remains="+spirit.enabled);
        if(!shared||blankSpirit.enabled||!spirit.enabled)failed++;
        var away=Ground(-262,15.8f);
        Place(local,away);yield return new WaitForSeconds(.77f);
        bool farHidden=!spirit.enabled && Gel()==emptyGel;
        Place(local,Ground(-262,24.2f));yield return new WaitForSeconds(.83f);
        log("Distance culling far="+farHidden+" near restored="+(spirit.enabled&&Contents()==model)+" graphics failures="+failed);
        if(!farHidden||!spirit.enabled||Contents()!=model)failed++;
        var changed=liveData.Clone();
        changed.m_customData.Remove("flg.tame.payload");
        ItemDrop.SaveToZDO(changed,zdo);
        yield return new WaitForSeconds(.72f);
        bool hid=!spirit.enabled;
        zdo.Set(ZDOVars.s_itemData,saved);
        yield return new WaitForSeconds(.72f);

        log($"Simulated delayed blob: hid={hid} restored={spirit.enabled} shared={Contents()==model} live item unchanged={liveData==solid.m_itemData && liveData.m_customData["flg.tame.payload"]==originalPayload}");
        if(!hid||!spirit.enabled||Contents()!=model||liveData!=solid.m_itemData||liveData.m_customData["flg.tame.payload"]!=originalPayload)throw new Exception("Replication visual refresh failed");
        // Real captures of three other sizes, in the same offline world.
        Arrange(clear,-263.68f,180);
        Arrange(solid,-262.84f,180);
        var more=new System.Collections.Generic.List<ItemDrop>();
        int n=0;
        foreach(string id in new[]{"Boar","Hen","Lox"}){
            yield return new WaitForSecondsRealtime(3.2f);
            Place(local,Ground(-262,24.2f));
            inv.AddItem(prefab,1);
            var fresh=inv.GetAllItems().Single(i=>i.m_dropPrefab&&i.m_dropPrefab.name=="FLG_TamingOrb");
            var animal=Object.Instantiate(ZNetScene.instance.GetPrefab(id),Ground(-259.00f,24.25f)+Vector3.up*.24f,Quaternion.Euler(0,0,0));
            animal.GetComponent<Character>().SetTamed(true);
            yield return new WaitForSeconds(.2f);
            var handled=animal.GetComponent<Tameable>().UseItem(local,fresh);
            var end=Time.realtimeSinceStartup+5f;
            while((animal||!fresh.m_customData.ContainsKey("flg.tame.payload")||fresh.m_customData.ContainsKey("flg.tame.pending"))&&Time.realtimeSinceStartup<end)yield return null;
            log($"REAL {id} handled={handled} removed={!animal} icon={fresh.GetIcon().texture.name} payload={fresh.m_customData.ContainsKey("flg.tame.payload")}");
            if(animal||!fresh.m_customData.ContainsKey("flg.tame.payload")||fresh.m_customData.ContainsKey("flg.tame.pending")){failed++;break;}
            string token=fresh.m_customData["flg.tame.orbId"];
            if(!local.DropItem(inv,fresh,1))throw new Exception("Could not drop "+id);
            var drop=Object.FindObjectsByType<ItemDrop>(FindObjectsSortMode.None).Single(d=>d&&d.m_itemData.m_customData.TryGetValue("flg.tame.orbId",out var key)&&key==token);
            more.Add(drop);
            Arrange(drop,-262f+n*.84f,180);
            n++;
            Physics.SyncTransforms();
            yield return new WaitForSeconds(1.2f);
            var newCore=drop.transform.Find("attach/model");
            var newModel=newCore.Find("Contents").GetComponent<MeshFilter>().sharedMesh;
            log($"REAL DROP {id} mesh={newModel.name} screen={newCore.Find("Core").GetComponent<MeshRenderer>().sharedMaterial.shader.name}");
            if(newModel.name!="FLG Miniature "+id)failed++;
            Shot("real-"+id,newCore.position+new Vector3(.03f,.22f,-1.43f),newCore.position,36);
        }
        var groupAt=Ground(-262,28)+Vector3.up*.64f;
        Shot("group",groupAt+new Vector3(0,.66f,-3.53f),groupAt,39);
        Shot("group-angle",groupAt+new Vector3(1.41f,1.04f,-3.35f),groupAt,40);
        Shot("group-three",groupAt+new Vector3(.84f,.45f,-2.33f),groupAt+Vector3.right*.84f,36);
        Shot("group-four",groupAt+new Vector3(.42f,.53f,-3.04f),groupAt+Vector3.right*.42f,36);
        yield return new WaitForSecondsRealtime(2.2f);
        cam.enabled=false;
        solid.Pickup(local);
        clear.Pickup(local);
        yield return new WaitForSeconds(.4f);
        var again=inv.GetAllItems().Where(i=>i.m_dropPrefab&&i.m_dropPrefab.name=="FLG_TamingOrb").ToArray();
        item=again.Single(i=>i.m_customData.ContainsKey("flg.tame.payload"));
        log("Picked up orbs="+again.Length+" preserved payload="+(item.m_customData["flg.tame.payload"]==originalPayload)+" drops removed="+(!solid&&!clear)+" icon retained="+(item.GetIcon()==filled));
        if(again.Length!=2||solid||clear||item.m_customData["flg.tame.payload"]!=originalPayload||item.GetIcon()!=filled)throw new Exception("Bad pickup");
        yield return new WaitForSecondsRealtime(.25f);
        local.UseItem(inv,item,false);
        until=Time.realtimeSinceStartup+6;
        while((Has("payload")||Has("pending")) && Time.realtimeSinceStartup<until)yield return null;
        yield return new WaitForSeconds(.45f);
        var released=item.GetIcon();
        Icon("released",released);
        HudShot(log,"hud-released",item,released);
        int wolves=Character.GetAllCharacters().Count(c=>c && c.name.StartsWith("Wolf") && c.IsTamed());
        log($"RELEASE keys={Keys()} restored={released==empty} variant={item.m_variant} wolves={wolves}");
        if(Has("payload")||Has("pending")||wolves!=1||released!=empty||filled==empty||item.m_variant!=0)throw new Exception("Unexpected icon or world state");

        foreach(var d in more) if(d)d.Pickup(local);
        yield return new WaitForSeconds(.55f);
        var returned=inv.GetAllItems().Where(i=>i.m_dropPrefab&&i.m_dropPrefab.name=="FLG_TamingOrb").ToArray();
        log($"After all pickups orbs={returned.Length} filled={returned.Count(i=>i.m_customData.ContainsKey("flg.tame.payload"))}");
        if(returned.Length!=5||returned.Count(i=>i.m_customData.ContainsKey("flg.tame.payload"))!=3)failed++;
        var sourceMesh=ZNetScene.instance.GetPrefab("Wolf").GetComponentInChildren<SkinnedMeshRenderer>().sharedMesh;
        AccessTools.Method(AccessTools.TypeByName("FeedLikeGrandma.TamingOrbSystem"),"ClearCreatureVisuals").Invoke(null,null);
        yield return null; yield return null;
        log("Cleanup released baked mesh="+(!model)+" retained original="+!!sourceMesh);
        if(model||!sourceMesh)failed++;
        if(failed!=0)throw new Exception("Visual failures "+failed);log("PASS model, capture, release, icons");
    }
}
