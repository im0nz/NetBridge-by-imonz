namespace NetBridge.Models;

public enum ShareDestinationMode
{
    Hotspot,
    Lan
}

public sealed class QuickPreset
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");
    public string ProfileName { get; set; } = "Quick Profile";
    public string HotspotSsid { get; set; } = "NetBridge_imonz";
    public string HotspotPassword { get; set; } = "imonz12345";
    public ShareDestinationMode Mode { get; set; } = ShareDestinationMode.Hotspot;
    public string LanAdapterId { get; set; } = string.Empty;
    public string DnsPresetKey { get; set; } = "default";
    public string CustomPrimaryDns { get; set; } = string.Empty;
    public string CustomSecondaryDns { get; set; } = string.Empty;
    public bool ConsoleModeEnabled { get; set; }
    public bool KillSwitchEnabled { get; set; } = true;
}

public sealed class AppSettings
{
    public bool IsEnglish { get; set; }
    public bool IsAdvancedMode { get; set; }
    public string SelectedThemeKey { get; set; } = "ObsidianGreen";
    public string HotspotSsid { get; set; } = "NetBridge_imonz";
    public string HotspotPassword { get; set; } = "imonz12345";
    public ShareDestinationMode DestinationMode { get; set; } = ShareDestinationMode.Hotspot;
    public string SelectedLanAdapterId { get; set; } = string.Empty;
    public string SelectedDnsPresetKey { get; set; } = "default";
    public string CustomPrimaryDns { get; set; } = "1.1.1.1";
    public string CustomSecondaryDns { get; set; } = "1.0.0.1";
    public bool ConsoleModeEnabled { get; set; }
    public bool KillSwitchEnabled { get; set; } = true;
    public bool StartWithWindows { get; set; }
    public string CustomProxyHost { get; set; } = "127.0.0.1";
    public int CustomProxyPort { get; set; }
    public List<QuickPreset> Presets { get; set; } = [];
}

public sealed class RecoveryState
{
    public bool IsDirty { get; set; }
    public string PublicAdapterName { get; set; } = string.Empty;
    public string PrivateAdapterName { get; set; } = string.Empty;
    public bool HotspotWasStarted { get; set; }
    public bool TunBridgeWasStarted { get; set; }
    public bool KillSwitchRuleActive { get; set; }
    public DateTime TimestampUtc { get; set; } = DateTime.UtcNow;
}
