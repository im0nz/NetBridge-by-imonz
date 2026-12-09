using NetBridge.Services;

namespace NetBridge.Models;

public sealed class DnsPreset
{
    public string Key { get; set; } = string.Empty;
    public string NameFa { get; set; } = string.Empty;
    public string NameEn { get; set; } = string.Empty;
    public string PrimaryDns { get; set; } = string.Empty;
    public string SecondaryDns { get; set; } = string.Empty;
    public bool IsDefault { get; set; }
    public bool IsCustom { get; set; }

    public string DisplayLabel
    {
        get
        {
            string title = LocalizationService.Instance.IsEnglish ? NameEn : NameFa;
            return IsDefault || IsCustom ? title : $"{title}  [{PrimaryDns} / {SecondaryDns}]";
        }
    }

    public static List<DnsPreset> GetBuiltInPresets() =>
    [
        new DnsPreset { Key = "default", NameFa = "پیش‌فرض VPN (خودکار)", NameEn = "VPN Default (Automatic)", IsDefault = true },
        new DnsPreset { Key = "radar", NameFa = "رادار گیم (Radar Game)", NameEn = "Radar Game (Anti-Sanction)", PrimaryDns = "10.202.10.10", SecondaryDns = "10.202.10.11" },
        new DnsPreset { Key = "electro", NameFa = "الکترو (Electro)", NameEn = "Electro DNS", PrimaryDns = "78.157.42.100", SecondaryDns = "78.157.42.101" },
        new DnsPreset { Key = "shecan", NameFa = "شکن (Shecan)", NameEn = "Shecan DNS", PrimaryDns = "178.22.122.100", SecondaryDns = "185.51.200.2" },
        new DnsPreset { Key = "begzar", NameFa = "بگذر (Begzar)", NameEn = "Begzar DNS", PrimaryDns = "185.55.226.26", SecondaryDns = "185.55.225.25" },
        new DnsPreset { Key = "cloudflare", NameFa = "Cloudflare (سریع و جهانی)", NameEn = "Cloudflare (1.1.1.1)", PrimaryDns = "1.1.1.1", SecondaryDns = "1.0.0.1" },
        new DnsPreset { Key = "google", NameFa = "Google DNS", NameEn = "Google Public DNS", PrimaryDns = "8.8.8.8", SecondaryDns = "8.8.4.4" },
        new DnsPreset { Key = "custom", NameFa = "DNS سفارشی (Custom)", NameEn = "Custom DNS", IsCustom = true }
    ];
}
