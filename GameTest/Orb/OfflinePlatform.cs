using System;
using System.Collections.Generic;
using System.Linq;
using Splatform;

internal sealed class OfflinePlatform : IDistributionPlatform, ILocalUser, IPrivilegeProvider, IUIProvider, IPreferencesProvider
{
    public Platform Platform => new Platform("Local");
    public ILocalUser LocalUser => this;
    public IUIProvider UIProvider => this;
    public IPrivilegeProvider PrivilegeProvider => this;
    public IPreferencesProvider PreferencesProvider => this;
    public IHardwareInfoProvider HardwareInfoProvider => null;
    public IPerformanceCharacteristicsProvider PerformanceCharacteristicsProvider => null;
    public IPLMProvider PLMProvider => null;
    public ISaveDataProvider SaveDataProvider => null;
    public IRelationsProvider RelationsProvider => null;
    public IAchievementManager AchievementManager => null;
    public IMatchmakingProvider MatchmakingProvider => null;
    public IAuthenticationProvider AuthenticationProvider => null;
    public IInputDeviceManager InputDeviceManager => null;
    public IActivityProvider ActivityProvider => null;
    public string Locale => null;
    public void SetMultiplayerUsage(MultiplayerUsage usage) {}
    public void SetCrossplayPrivilege(PrivilegeResult privilege) {}
    public SignInLocalUserUI SignInLocalUser => null;
    public ShowUserProfileUI ShowUserProfile => null;
    public ResolvePrivilegeUI ResolvePrivilege => null;
    public InviteUsersUI InviteUsers => null;
    public VirtualKeyboardUI VirtualKeyboard => null;
    public WebBrowserUI WebBrowser => null;
    public ConnectToNetworkUI ConnectToNetwork => null;
    public void InitializeAsync(PlatformConfiguration cfg, AsyncOperationCompletedHandler done) => done(true);
    public void Update() {}
    public void Dispose() {}
    public bool IsSignedIn => false;
    public event SignedInHandler SignedIn {add {} remove {}}
    public event PlatformSignOutHandler PlatformSignOut {add {} remove {}}
    public PrivilegeResult CheckPrivilege(Privilege p) => PrivilegeResult.Restricted;
    public string DisplayName => "Offline";
    public PlatformUserID PlatformUserID => new PlatformUserID(Platform, 1234UL);
    readonly Dictionary<string, object> prefs = new Dictionary<string, object>();
    public bool IsInitialized => true;
    public void InitializeAsync(byte[] data, InitializePreferencesCompletedHandler done) => done(true);
    public bool Serialize(out byte[] data) {data = null; return true;}
    public void SetFloat(string k, float v) => prefs[k] = v;
    public void SetInt(string k, int v) => prefs[k] = v;
    public void SetString(string k, string v) => prefs[k] = v;
    bool Read<T>(string k, out T value) { if(prefs.TryGetValue(k, out var v) && v is T typed) {value = typed; return true;} value=default; return false; }
    public bool TryGetFloat(string k, out float v) => Read(k,out v);
    public bool TryGetInt(string k, out int v) => Read(k,out v);
    public bool TryGetString(string k, out string v) => Read(k,out v);
    public bool HasKey(string k) => prefs.ContainsKey(k);
    public void DeleteKey(string k) => prefs.Remove(k);
    public void DeleteAll() => prefs.Clear();
    public string[] GetAllKeys() => prefs.Keys.ToArray();
}
