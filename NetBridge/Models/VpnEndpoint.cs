using System.Windows.Media;
using NetBridge.Services;

namespace NetBridge.Models;

public enum VpnEndpointKind
{
    VirtualAdapter,
    LocalProxy
}

public sealed class VpnEndpoint
{
    public string Id { get; set; } = string.Empty;
    public string DisplayName { get; set; } = string.Empty;
    public string SubtitleFa { get; set; } = string.Empty;
    public string SubtitleEn { get; set; } = string.Empty;
    public string ProcessName { get; set; } = string.Empty;
    public string ExecutablePath { get; set; } = string.Empty;
    public ImageSource? AppIcon { get; set; }
    public VpnEndpointKind Kind { get; set; }

    // For VirtualAdapter
    public string AdapterName { get; set; } = string.Empty;
    public string AdapterDescription { get; set; } = string.Empty;
    public string InterfaceId { get; set; } = string.Empty;
    public string LocalIpAddress { get; set; } = string.Empty;

    // For LocalProxy (adapter-less VPNs/proxies)
    public string ProxyHost { get; set; } = "127.0.0.1";
    public int ProxyPort { get; set; }
    public string ProxyScheme { get; set; } = "socks5";

    public bool IsVerified { get; set; }
    public int LatencyMs { get; set; }

    public string LocalizedSubtitle => LocalizationService.Instance.IsEnglish ? SubtitleEn : SubtitleFa;

    public string StatusBadgeText
    {
        get
        {
            bool en = LocalizationService.Instance.IsEnglish;
            if (!IsVerified)
                return en ? "Checking..." : "در حال بررسی...";
            if (LatencyMs > 0)
                return en ? $"Connected ({LatencyMs}ms)" : $"متصل ({LatencyMs}ms)";
            return en ? "Connected" : "متصل و تایید شده";
        }
    }
}
