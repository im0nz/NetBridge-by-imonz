using CommunityToolkit.Mvvm.ComponentModel;

namespace NetBridge.Services;

/// <summary>
/// Live bilingual (Persian / English) localization provider with automatic RTL/LTR switching.
/// </summary>
public sealed partial class LocalizationService : ObservableObject
{
    public static LocalizationService Instance { get; } = new();

    [ObservableProperty]
    private bool _isEnglish;

    public string CurrentLanguageCode => IsEnglish ? "EN" : "FA";
    public string SwitchButtonLabel => IsEnglish ? "فارسی (FA)" : "English (EN)";
    public string FlowDirectionStr => IsEnglish ? "LeftToRight" : "RightToLeft";

    // Header & Mode Switcher
    public string AppSubtitle => IsEnglish
        ? "Smart VPN & Proxy to Wi-Fi Hotspot / LAN Bridge"
        : "تبدیل هوشمند هر VPN و پروکسی به هات‌اسپات و کابل LAN";

    public string SimpleModeLabel => IsEnglish
        ? "Simple Mode"
        : "حالت ساده";

    public string AdvancedModeLabel => IsEnglish
        ? "Advanced Mode"
        : "حالت پیشرفته";

    public string ThemeLabel => IsEnglish
        ? "Theme:"
        : "تم رنگی:";

    public string SimpleModeHint => IsEnglish
        ? "Quick one-click mode with automatic network & security settings. Switch to Advanced Mode for DNS, ports, and profiles."
        : "حالت سریع و یک‌کلیکی با تنظیمات خودکار و بهینه — برای دسترسی به DNS، پورت دستی و پروفایل‌ها، حالت پیشرفته را فعال کنید.";

    public string ConsoleModeLabel => IsEnglish
        ? "Console Mode (PS5 / Xbox)"
        : "حالت کنسول (PS5 / Xbox)";

    public string ConsoleModeTooltip => IsEnglish
        ? "Optimizes MTU (1420/1450) and enables UPnP for Open/Moderate NAT on gaming consoles"
        : "بهینه‌سازی MTU و فعال‌سازی UPnP برای دستیابی به NAT Open در کنسول‌های بازی";

    public string KillSwitchLabel => IsEnglish
        ? "Kill-Switch"
        : "Kill-Switch امنیتی";

    public string KillSwitchTooltip => IsEnglish
        ? "Immediately blocks shared traffic if the VPN drops unexpectedly so your real IP is never leaked"
        : "در صورت قطع ناگهانی VPN، اینترنت خروجی فوراً مسدود می‌شود تا IP واقعی لو نرود";

    // Step 1: Source VPN
    public string Step1Title => IsEnglish
        ? "1. Select Active VPN or Local Proxy"
        : "۱. انتخاب VPN یا پروکسی فعال";

    public string RefreshListLabel => IsEnglish
        ? "Refresh"
        : "بروزرسانی";

    public string CustomProxyPortLabel => IsEnglish
        ? "Manual Proxy Port (SOCKS5):"
        : "پورت پروکسی دستی (SOCKS5):";

    // Step 2: Destination
    public string Step2Title => IsEnglish
        ? "2. Share Destination & Network Settings"
        : "۲. نحوه اشتراک‌گذاری و تنظیمات شبکه";

    public string ModeHotspotLabel => IsEnglish
        ? "Wi-Fi Hotspot"
        : "هات‌اسپات وای‌فای (Wi-Fi)";

    public string ModeLanLabel => IsEnglish
        ? "LAN Ethernet Cable"
        : "کابل شبکه (LAN)";

    public string SsidLabel => IsEnglish
        ? "Hotspot Wi-Fi Name (SSID):"
        : "نام وای‌فای هات‌اسپات (SSID):";

    public string PasswordLabel => IsEnglish
        ? "Hotspot Password (min 8 chars):"
        : "رمز عبور هات‌اسپات (حداقل ۸ کاراکتر):";

    public string ScanQrLabel => IsEnglish
        ? "Scan with Phone"
        : "اسکن با گوشی";

    public string SelectLanPortLabel => IsEnglish
        ? "Target Ethernet (LAN) Adapter:"
        : "انتخاب پورت کابل شبکه (LAN):";

    public string SmartDnsLabel => IsEnglish
        ? "Smart DNS on Shared Output (Anti-Sanction & Gaming):"
        : "تنظیم خودکار DNS روی خروجی (ضدتحریم و گیمینگ):";

    // Presets & Startup
    public string PresetsTitle => IsEnglish
        ? "Quick Profiles:"
        : "پروفایل‌های آماده:";

    public string PresetNamePlaceholder => IsEnglish
        ? "Profile name..."
        : "نام پروفایل...";

    public string ApplyPresetLabel => IsEnglish ? "Apply" : "اعمال";
    public string SavePresetLabel => IsEnglish ? "Save" : "ذخیره";
    public string DeletePresetLabel => IsEnglish ? "Delete" : "حذف";

    public string StartWithWindowsLabel => IsEnglish
        ? "Start with Windows"
        : "اجرای خودکار با ویندوز";

    // Primary Action & Footer
    public string StartSharingText => IsEnglish
        ? "START SHARING"
        : "شروع اشتراک‌گذاری";

    public string StopSharingText => IsEnglish
        ? "STOP SHARING"
        : "توقف اشتراک‌گذاری";

    public string ConnectedDevicesTitle => IsEnglish
        ? "Connected Devices & Live Speed"
        : "دستگاه‌های متصل و سرعت لحظه‌ای";

    public string NoDevicesText => IsEnglish
        ? "No devices connected yet."
        : "هنوز دستگاهی متصل نشده است.";

    public string FooterTagline => IsEnglish
        ? "NetBridge — Zero-Install Portable Edition for Windows 10 & 11"
        : "NetBridge — نسخه پرتابل بدون نیاز به نصب ویژه ویندوز ۱۰ و ۱۱";

    public void SetLanguage(bool english)
    {
        if (IsEnglish == english) return;
        IsEnglish = english;
        OnPropertyChanged(string.Empty);
    }

    public void ToggleLanguage() => SetLanguage(!IsEnglish);
}
