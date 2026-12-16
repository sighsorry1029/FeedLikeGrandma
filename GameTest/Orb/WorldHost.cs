using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using BepInEx;
using HarmonyLib;
using Splatform;
using UnityEngine;
using UnityEngine.SceneManagement;

[BepInPlugin("local.FLG.WorldHost", "Offline FLG test world", "1.0.0")]

public sealed class WorldHost : BaseUnityPlugin
{
    static string file;
    static string mode;

    static readonly Harmony H = new Harmony("local.FLG.WorldHost");
    static void Log(string line) => File.AppendAllText(file, line + "\n");
    static void Patch(Type type, string method, string prefix)
    {
        H.Patch(AccessTools.Method(type,method), prefix: new HarmonyMethod(typeof(WorldHost),prefix));
    }
    static bool Skip() => false;
    static bool NoService(ref bool __result) { __result=true; return false; }
    static bool LocalPlatform()
    {
        PlatformManager.SetDistributionPlatform(new OfflinePlatform());
        var callback = (AsyncOperationCompletedHandler)Delegate.CreateDelegate(typeof(AsyncOperationCompletedHandler), AccessTools.Method(typeof(PlatformInitializer), "OnInitializeCompleted"));
        PlatformManager.InitializeAsync(default, callback);
        AccessTools.Field(typeof(PlatformInitializer),"s_startedStorageInitialization").SetValue(null,true);
        Log("Local platform ready");
        return false;
    }
    static IEnumerable<CodeInstruction> OfflineNet(IEnumerable<CodeInstruction> source)
    {
        bool strip=false;
        foreach(var ci in source)
        {
            if(ci.operand is MethodInfo method)
            {
                if(method.DeclaringType==typeof(SteamManager) && method.Name=="Initialize") strip=true;
                if(method.DeclaringType==typeof(ZPlayFabMatchmaking) && method.Name=="Initialize") {strip=false;continue;}
            }
            if(!strip) yield return ci;
        }
    }
    void Awake()
    {
        var args=Environment.GetCommandLineArgs();
        int index=Array.IndexOf(args,"-flgworld");
        if(!CreatureWorld.Open(args,index,out _,out var report))return;
        int option=Array.IndexOf(args,"-orbCase");
        if(option<0 || option+1>=args.Length)return;
        mode=args[option+1];
        if(mode!="Headless" && mode!="Visual" && mode!="Effects" && mode!="Barrel" && mode!="Hammer")return;
        file=report;
        try
        {
            var saves=CreatureWorld.Saves;
            Utils.SetSaveDataPath(saves);

            Application.logMessageReceived += OnMessage;
            Patch(typeof(PlatformInitializer),"InitializePlatform",nameof(LocalPlatform));
            Patch(typeof(FejdStartup),"AwakeSteam",nameof(NoService));
            Patch(typeof(FejdStartup),"AwakePlayFab",nameof(NoService));
            Patch(typeof(FejdStartup),"Start",nameof(Skip));
            Patch(typeof(FejdStartup),"Update",nameof(Skip));
            Patch(AccessTools.TypeByName("MultiBackendMatchmaking"),"Update",nameof(Skip));
            Patch(typeof(ZNet),"OpenServer",nameof(Skip));
            CreatureWorld.ProtectPreferences(Patch,nameof(Skip));
            H.Patch(AccessTools.Method(typeof(ZNet),"Awake"),transpiler:new HarmonyMethod(typeof(WorldHost),nameof(OfflineNet)));
            SceneManager.sceneLoaded += (scene, mode) => Log("Scene "+scene.name+" t="+Time.realtimeSinceStartup);
            Log("Local harness ready");
        }
        catch(Exception e){Log("FAIL "+e); CreatureWorld.Exit(1);}
    }
    static int errors, headlessMessages;
    static void OnMessage(string message,string stack,LogType type)
    {
        if(type!=LogType.Exception && type!=LogType.Error)return;
        if(type==LogType.Error && SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null &&
           (message.StartsWith("AsyncResourceUpload failed.") || message.StartsWith("This custom render path shader") ||
            message.StartsWith("Could not find material Hidden/Video") || message.StartsWith("Could not find video decode shader")))
        {
            headlessMessages++;
            return;
        }
        if(++errors<=6) Log(type+" "+message+" "+stack);
    }
    IEnumerator Start()
    {
        if(file==null) yield break;
        var pending = new Stack<IEnumerator>();
        pending.Push(Run());
        while(pending.Count>0)
        {
            object item;
            try
            {
                var e=pending.Peek();
                if(!e.MoveNext()){pending.Pop();continue;}
                item=e.Current;
                if(item is IEnumerator inner){pending.Push(inner);continue;}
            }
            catch(Exception ex){Log("FAIL "+ex);CreatureWorld.Exit(1);yield break;}
            yield return item;
        }
        Log("COMPLETE world errors="+errors+" headlessRenderMessages="+headlessMessages);
        CreatureWorld.Exit(errors==0 ? 0u : 1u);
    }
    static IEnumerator Run()
    {
        float deadline=Time.realtimeSinceStartup+60;
        FejdStartup menu;
        while(!(menu=FindFirstObjectByType<FejdStartup>()) && Time.realtimeSinceStartup<deadline)yield return null;
        if(!menu)throw new TimeoutException("start");
        if(Path.GetFullPath(Utils.GetSaveDataPath(FileHelpers.FileSource.Local)).TrimEnd(Path.DirectorySeparatorChar)!=CreatureWorld.Saves)throw new InvalidOperationException("save root");
        Log("Loading test world");
        var profile=new PlayerProfile("flgtest", FileHelpers.FileSource.Local);
        profile.SetName("FLGtest");
        profile.m_firstSpawn=false;
        if(!profile.Save())throw new InvalidOperationException("profile save");
        Game.SetProfile("flgtest",FileHelpers.FileSource.Local);
        var world = new World("FLGtest","WallaceDallace") {m_fileSource=FileHelpers.FileSource.Local};
        SaveSystem.SetSaveNumber(0u);
        world.SaveWorldFWLData(DateTime.Now);
        ZNet.SetServer(true,false,false,"Local","",world);
        SystemResourceManager.FastLoadScene(menu.m_mainScene);
        deadline=Time.realtimeSinceStartup+130;
        while((!Player.m_localPlayer||!Player.m_localPlayer.IsOnGround()||Player.m_localPlayer.InCutscene()) && Time.realtimeSinceStartup<deadline)yield return null;
        if(!Player.m_localPlayer||!Player.m_localPlayer.IsOnGround()||!ZNet.instance.IsServer()||ZNet.IsOpenServer()||ZNet.World!=world)throw new Exception("Local player, world or solo ownership unavailable");
        // Let the native first-spawn animation enter and leave its cutscene tag.
        yield return new WaitForSeconds(3f);
        while((Player.m_localPlayer.InCutscene()||!Player.m_localPlayer.IsOnGround()) && Time.realtimeSinceStartup<deadline)yield return null;
        var local=Player.m_localPlayer;
        Log($"PLAYER cutscene={local.InCutscene()} ghost={local.InGhostMode()} fly={local.InDebugFlyMode()} dead={local.IsDead()} grounded={local.IsOnGround()} type={AccessTools.TypeByName("Character")}");
        Log("READY "+SceneManager.GetActiveScene().name+" seed="+world.m_seedName+" local="+Player.m_localPlayer.transform.position+" t="+Time.realtimeSinceStartup);
        if(SystemInfo.graphicsDeviceType!=UnityEngine.Rendering.GraphicsDeviceType.Null)
        {
            EnvMan.instance.m_debugTimeOfDay=true;
            EnvMan.instance.m_debugTime=.45f;
            EnvMan.instance.SetForceEnvironment("Clear");
        }
        bool headless=SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null;
        if((mode=="Headless")!=headless)throw new Exception("Unexpected graphics mode for "+mode);
        switch(mode)
        {
            case "Headless": yield return OrbHeadless.Run(Log); break;
            case "Visual":   yield return OrbVisual.Run(Log,CreatureWorld.Captures); break;
            case "Barrel":   yield return OrbVisual.Run(Log,CreatureWorld.Captures,true); break;
            case "Hammer":   yield return OrbVisual.CheckHammer(Log); break;
            case "Effects":  yield return OrbEffects.Run(Log); break;
        }
        Log("PASS OrbWorld "+mode);
    }
}
