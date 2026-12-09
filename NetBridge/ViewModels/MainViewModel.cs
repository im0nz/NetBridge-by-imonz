using System.Collections.ObjectModel;
using System.Diagnostics;
using System.Windows;
using System.Windows.Media.Imaging;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using NetBridge.Models;
using NetBridge.Services;

namespace NetBridge.ViewModels;

public partial class MainViewModel : ObservableObject
{
    private readonly VpnDetectorService _vpnDetector;
    private readonly TunBridgeService _tunBridge;
    private readonly HotspotAndIcsService _hotspotAndIcs;
    private readonly QrCodeService _qrCodeService;
    private readonly GitHubUpdaterService _updaterService;
    private readonly SettingsAndStartupService _settingsService;

    private CancellationTokenSource? _monitorCts;
    private GitHubUpdateInfo? _pendingUpdate;
    private bool _killSwitchTriggered;
    private long _lastBytesSent;
    private long _lastBytesReceived;

    public LocalizationService Loc => LocalizationService.Instance;
    public List<ThemeOption> AvailableThemes => ThemeService.AvailableThemes;

    public ObservableCollection<VpnEndpoint> DetectedVpns { get; } = [];
    public ObservableCollection<NetworkAdapterItem> LanAdapters { get; } = [];
    public ObservableCollection<DnsPreset> DnsPresets { get; } = new(DnsPreset.GetBuiltInPresets());
    public ObservableCollection<ConnectedClientInfo> ConnectedClients { get; } = [];
    public ObservableCollection<QuickPreset> SavedPresets { get; } = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSimpleMode))]
    private bool _isAdvancedMode;

   public bool IsSimpleMode
{
    get => !IsAdvancedMode;
    set
    {
        if (IsAdvancedMode == value)
            IsAdvancedMode = !value;
    }
}

    [ObservableProperty] private ThemeOption? _selectedTheme;
    [ObservableProperty] private VpnEndpoint? _selectedVpn;
    [ObservableProperty] private NetworkAdapterItem? _selectedLanAdapter;
    [ObservableProperty] private DnsPreset? _selectedDnsPreset;
    [ObservableProperty] private QuickPreset? _selectedQuickPreset;

    [ObservableProperty] private string _hotspotSsid = "NetBridge_imonz";
    [ObservableProperty] private string _hotspotPassword = "imonz12345";
    [ObservableProperty] private BitmapImage? _hotspotQrCode;

    [ObservableProperty] private bool _isHotspotMode = true;
    [ObservableProperty] private bool _isLanMode;
    [ObservableProperty] private bool _isCustomDnsVisible;
    [ObservableProperty] private string _customPrimaryDns = "1.1.1.1";
    [ObservableProperty] private string _customSecondaryDns = "1.0.0.1";
    [ObservableProperty] private string _customProxyPortText = string.Empty;

    [ObservableProperty] private bool _consoleModeEnabled;
    [ObservableProperty] private bool _killSwitchEnabled = true;
    [ObservableProperty] private bool _startWithWindows;

    [ObservableProperty] private bool _isSharingActive;
    [ObservableProperty] private bool _isBusy;
    [ObservableProperty] private string _statusMessage = "آماده اتصال — یک VPN انتخاب کنید و دکمه شروع را بزنید.";
    [ObservableProperty] private string _primaryButtonText = "شروع اشتراک‌گذاری";
    [ObservableProperty] private string _appVersionText = $"v{GitHubUpdaterService.GetCurrentVersionString()}";
    [ObservableProperty] private string _liveSpeedText = "↓ 0 KB/s   ↑ 0 KB/s";

    [ObservableProperty] private bool _isUpdateAvailable;
    [ObservableProperty] private string _updateButtonText = "بررسی آپدیت";
    [ObservableProperty] private string _newPresetName = string.Empty;

    public event Action<bool>? SharingStateChanged;

    public MainViewModel(
        VpnDetectorService vpnDetector,
        TunBridgeService tunBridge,
        HotspotAndIcsService hotspotAndIcs,
        QrCodeService qrCodeService,
        GitHubUpdaterService updaterService,
        SettingsAndStartupService settingsService)
    {
        _vpnDetector = vpnDetector;
        _tunBridge = tunBridge;
        _hotspotAndIcs = hotspotAndIcs;
        _qrCodeService = qrCodeService;
        _updaterService = updaterService;
        _settingsService = settingsService;

        LoadSavedSettings();
        RegenerateQrCode();
        RefreshLocalizedLabels();
    }

    public async Task InitializeAsync()
    {
        await _hotspotAndIcs.RecoverIfDirtyOnStartupAsync();
        await RefreshNetworkStateAsync();
        _ = CheckGitHubUpdatesSilentAsync();
        StartBackgroundMonitor();
    }

    private void LoadSavedSettings()
    {
        AppSettings s = _settingsService.LoadSettings();
        Loc.SetLanguage(s.IsEnglish);

        IsAdvancedMode = s.IsAdvancedMode;
        SelectedTheme = AvailableThemes.FirstOrDefault(t =>
            t.Key.Equals(s.SelectedThemeKey, StringComparison.OrdinalIgnoreCase)) ?? AvailableThemes.First();
        ThemeService.ApplyTheme(SelectedTheme.Key);

        HotspotSsid = s.HotspotSsid;
        HotspotPassword = s.HotspotPassword;
        IsHotspotMode = s.DestinationMode == ShareDestinationMode.Hotspot;
        IsLanMode = s.DestinationMode == ShareDestinationMode.Lan;
        CustomPrimaryDns = s.CustomPrimaryDns;
        CustomSecondaryDns = s.CustomSecondaryDns;
        CustomProxyPortText = s.CustomProxyPort > 0 ? s.CustomProxyPort.ToString() : string.Empty;
        ConsoleModeEnabled = s.ConsoleModeEnabled;
        KillSwitchEnabled = s.KillSwitchEnabled;
        StartWithWindows = s.StartWithWindows;

        SelectedDnsPreset = DnsPresets.FirstOrDefault(d => d.Key == s.SelectedDnsPresetKey) ?? DnsPresets.First();

        SavedPresets.Clear();
        foreach (var p in s.Presets)
            SavedPresets.Add(p);
    }

    private void PersistCurrentSettings()
    {
        int.TryParse(CustomProxyPortText.Trim(), out int customPort);
        var s = new AppSettings
        {
            IsEnglish = Loc.IsEnglish,
            IsAdvancedMode = IsAdvancedMode,
            SelectedThemeKey = SelectedTheme?.Key ?? "ObsidianGreen",
            HotspotSsid = HotspotSsid,
            HotspotPassword = HotspotPassword,
            DestinationMode = IsHotspotMode ? ShareDestinationMode.Hotspot : ShareDestinationMode.Lan,
            SelectedLanAdapterId = SelectedLanAdapter?.Id ?? string.Empty,
            SelectedDnsPresetKey = SelectedDnsPreset?.Key ?? "default",
            CustomPrimaryDns = CustomPrimaryDns,
            CustomSecondaryDns = CustomSecondaryDns,
            CustomProxyPort = customPort is > 0 and <= 65535 ? customPort : 0,
            ConsoleModeEnabled = ConsoleModeEnabled,
            KillSwitchEnabled = KillSwitchEnabled,
            StartWithWindows = StartWithWindows,
            Presets = SavedPresets.ToList()
        };
        _settingsService.SaveSettings(s);
    }

    [RelayCommand]
    private void SetSimpleMode() => IsAdvancedMode = false;

    [RelayCommand]
    private void SetAdvancedMode() => IsAdvancedMode = true;

    [RelayCommand]
    private void ToggleLanguage()
    {
        Loc.ToggleLanguage();
        RefreshLocalizedLabels();
        PersistCurrentSettings();

        var currentTheme = SelectedTheme;
        OnPropertyChanged(nameof(AvailableThemes));
        SelectedTheme = currentTheme;

        var currentDns = SelectedDnsPreset;
        var allDns = DnsPresets.ToList();
        DnsPresets.Clear();
        foreach (var item in allDns) DnsPresets.Add(item);
        SelectedDnsPreset = currentDns;

        var currentVpn = SelectedVpn;
        var allVpns = DetectedVpns.ToList();
        DetectedVpns.Clear();
        foreach (var item in allVpns) DetectedVpns.Add(item);
        SelectedVpn = currentVpn;
    }

    private void RefreshLocalizedLabels()
    {
        PrimaryButtonText = IsSharingActive ? Loc.StopSharingText : Loc.StartSharingText;
        if (!IsUpdateAvailable)
        {
            UpdateButtonText = Loc.IsEnglish ? "Check Update" : "بررسی آپدیت";
        }
        if (!IsSharingActive)
        {
            StatusMessage = Loc.IsEnglish
                ? "Ready — Select an active VPN or proxy and click Start Sharing."
                : "آماده اتصال — یک VPN انتخاب کنید و دکمه شروع را بزنید.";
        }
    }

    partial void OnIsAdvancedModeChanged(bool value) => PersistCurrentSettings();

    partial void OnSelectedThemeChanged(ThemeOption? value)
    {
        if (value is null) return;
        ThemeService.ApplyTheme(value.Key);
        PersistCurrentSettings();
    }

    partial void OnHotspotSsidChanged(string value) => RegenerateQrCode();
    partial void OnHotspotPasswordChanged(string value) => RegenerateQrCode();

    partial void OnIsHotspotModeChanged(bool value)
    {
        if (value) IsLanMode = false;
    }

    partial void OnIsLanModeChanged(bool value)
    {
        if (value) IsHotspotMode = false;
    }

    partial void OnSelectedDnsPresetChanged(DnsPreset? value)
    {
        IsCustomDnsVisible = value?.IsCustom == true;
    }

    partial void OnStartWithWindowsChanged(bool value)
    {
        _settingsService.SetStartWithWindows(value);
        PersistCurrentSettings();
    }

    private void RegenerateQrCode()
    {
        HotspotQrCode = _qrCodeService.GenerateWifiQrCode(HotspotSsid, HotspotPassword);
    }

    [RelayCommand]
    private async Task RefreshNetworkStateAsync()
    {
        if (IsBusy) return;
        IsBusy = true;
        StatusMessage = Loc.IsEnglish ? "Scanning active VPNs and network adapters..." : "در حال اسکن VPNها و کارت‌های شبکه...";

        try
        {
            string? previousVpnId = SelectedVpn?.Id;
            string? previousLanId = SelectedLanAdapter?.Id ?? _settingsService.LoadSettings().SelectedLanAdapterId;
            int.TryParse(CustomProxyPortText.Trim(), out int customPort);

            var vpns = await _vpnDetector.DetectActiveVpnsAsync("127.0.0.1", customPort);
            DetectedVpns.Clear();
            foreach (var v in vpns)
                DetectedVpns.Add(v);

            SelectedVpn = DetectedVpns.FirstOrDefault(v => v.Id == previousVpnId)
                          ?? DetectedVpns.FirstOrDefault(v => v.IsVerified)
                          ?? DetectedVpns.FirstOrDefault();

            var lans = _hotspotAndIcs.GetPhysicalEthernetAdapters();
            LanAdapters.Clear();
            foreach (var l in lans)
                LanAdapters.Add(l);

            SelectedLanAdapter = LanAdapters.FirstOrDefault(l => l.Id == previousLanId)
                                 ?? LanAdapters.FirstOrDefault();

            if (DetectedVpns.Count > 0)
            {
                StatusMessage = Loc.IsEnglish
                    ? $"Detected {DetectedVpns.Count} active VPN/Proxy connection(s)."
                    : $"{DetectedVpns.Count} اتصال VPN/پروکسی شناسایی شد.";
            }
            else
            {
                StatusMessage = Loc.IsEnglish
                    ? "No active VPN detected. Connect your VPN first and click Refresh."
                    : "هیچ VPN فعالی شناسایی نشد. ابتدا VPN خود را متصل کرده و دکمه بروزرسانی را بزنید.";
            }
        }
        catch (Exception ex)
        {
            StatusMessage = $"Error: {ex.Message}";
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ToggleSharingAsync()
    {
        if (IsBusy) return;

        if (IsSharingActive)
        {
            await StopSharingInternalAsync();
            return;
        }

        if (SelectedVpn is null)
        {
            StatusMessage = Loc.IsEnglish
                ? "Please select an active VPN from the list first."
                : "لطفاً ابتدا یک VPN فعال را از لیست انتخاب کنید.";
            return;
        }

        IsBusy = true;
        PersistCurrentSettings();

        try
        {
            StatusMessage = Loc.IsEnglish
                ? $"Verifying internet connectivity on {SelectedVpn.DisplayName}..."
                : $"در حال تست اینترنت {SelectedVpn.DisplayName}...";

            bool verified = await _vpnDetector.VerifyConnectivityAsync(SelectedVpn);
            if (!verified)
            {
                StatusMessage = Loc.IsEnglish
                    ? $"{SelectedVpn.DisplayName} has no internet access! Check your VPN connection."
                    : $"اتصال {SelectedVpn.DisplayName} اینترنت فعال ندارد! لطفاً اتصال VPN را بررسی کنید.";
                return;
            }

            string publicAdapterName;
            if (SelectedVpn.Kind == VpnEndpointKind.LocalProxy)
            {
                StatusMessage = Loc.IsEnglish
                    ? $"Creating virtual TUN adapter for {SelectedVpn.DisplayName}..."
                    : $"در حال ساخت تونل مجازی برای {SelectedVpn.DisplayName}...";

                publicAdapterName = await _tunBridge.StartBridgeAsync(
                    SelectedVpn.ProxyScheme,
                    SelectedVpn.ProxyHost,
                    SelectedVpn.ProxyPort);
            }
            else
            {
                publicAdapterName = SelectedVpn.AdapterName;
            }

            if (IsHotspotMode)
            {
                StatusMessage = Loc.IsEnglish
                    ? "Starting Wi-Fi Hotspot & sharing VPN internet..."
                    : "در حال راه‌اندازی هات‌اسپات و اشتراک‌گذاری اینترنت VPN...";

                await _hotspotAndIcs.StartHotspotSharingAsync(
                    publicAdapterName,
                    HotspotSsid,
                    HotspotPassword,
                    SelectedDnsPreset,
                    CustomPrimaryDns,
                    CustomSecondaryDns,
                    ConsoleModeEnabled);
            }
            else
            {
                if (SelectedLanAdapter is null)
                    throw new InvalidOperationException(Loc.IsEnglish ? "No target LAN adapter selected." : "کارت شبکه LAN مقصد انتخاب نشده است.");

                StatusMessage = Loc.IsEnglish
                    ? $"Sharing VPN internet over LAN ({SelectedLanAdapter.Name})..."
                    : $"در حال اشتراک‌گذاری اینترنت VPN روی کابل شبکه ({SelectedLanAdapter.Name})...";

                await _hotspotAndIcs.StartLanSharingAsync(
                    publicAdapterName,
                    SelectedLanAdapter.Id,
                    SelectedDnsPreset,
                    CustomPrimaryDns,
                    CustomSecondaryDns,
                    ConsoleModeEnabled);
            }

            (_lastBytesSent, _lastBytesReceived) = _hotspotAndIcs.GetPrivateAdapterTrafficBytes();
            _killSwitchTriggered = false;
            IsSharingActive = true;
            PrimaryButtonText = Loc.StopSharingText;
            StatusMessage = IsHotspotMode
                ? (Loc.IsEnglish
                    ? $"Active — Sharing {SelectedVpn.DisplayName} on Hotspot \"{HotspotSsid}\"."
                    : $"فعال — اینترنت {SelectedVpn.DisplayName} روی هات‌اسپات «{HotspotSsid}» در حال پخش است.")
                : (Loc.IsEnglish
                    ? $"Active — Sharing {SelectedVpn.DisplayName} over LAN cable."
                    : $"فعال — اینترنت {SelectedVpn.DisplayName} روی کابل LAN در حال پخش است.");

            SharingStateChanged?.Invoke(true);
        }
        catch (Exception ex)
        {
            await _hotspotAndIcs.StopAllSharingAsync();
            _tunBridge.StopBridge();
            IsSharingActive = false;
            PrimaryButtonText = Loc.StartSharingText;
            StatusMessage = $"Error: {ex.Message}";
            SharingStateChanged?.Invoke(false);
        }
        finally
        {
            IsBusy = false;
        }
    }

    public async Task StopSharingInternalAsync()
    {
        IsBusy = true;
        StatusMessage = Loc.IsEnglish
            ? "Stopping sharing & restoring Windows network settings..."
            : "در حال توقف اشتراک‌گذاری و بازگردانی تنظیمات شبکه...";
        try
        {
            await _hotspotAndIcs.StopAllSharingAsync();
            _tunBridge.StopBridge();
            ConnectedClients.Clear();
            LiveSpeedText = "↓ 0 KB/s   ↑ 0 KB/s";
            IsSharingActive = false;
            _killSwitchTriggered = false;
            PrimaryButtonText = Loc.StartSharingText;
            StatusMessage = Loc.IsEnglish
                ? "Sharing stopped and Windows network settings restored."
                : "اشتراک‌گذاری متوقف شد و تنظیمات شبکه ویندوز به حالت عادی بازگشت.";
            SharingStateChanged?.Invoke(false);
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void SaveQuickPreset()
    {
        string name = string.IsNullOrWhiteSpace(NewPresetName)
            ? $"{HotspotSsid} ({(IsHotspotMode ? "Wi-Fi" : "LAN")})"
            : NewPresetName.Trim();

        var preset = new QuickPreset
        {
            ProfileName = name,
            HotspotSsid = HotspotSsid,
            HotspotPassword = HotspotPassword,
            Mode = IsHotspotMode ? ShareDestinationMode.Hotspot : ShareDestinationMode.Lan,
            LanAdapterId = SelectedLanAdapter?.Id ?? string.Empty,
            DnsPresetKey = SelectedDnsPreset?.Key ?? "default",
            CustomPrimaryDns = CustomPrimaryDns,
            CustomSecondaryDns = CustomSecondaryDns,
            ConsoleModeEnabled = ConsoleModeEnabled,
            KillSwitchEnabled = KillSwitchEnabled
        };

        SavedPresets.Add(preset);
        SelectedQuickPreset = preset;
        NewPresetName = string.Empty;
        PersistCurrentSettings();
        StatusMessage = Loc.IsEnglish ? $"Profile \"{name}\" saved." : $"پروفایل «{name}» ذخیره شد.";
    }

    [RelayCommand]
    private void ApplyQuickPreset()
    {
        if (SelectedQuickPreset is null) return;

        HotspotSsid = SelectedQuickPreset.HotspotSsid;
        HotspotPassword = SelectedQuickPreset.HotspotPassword;
        IsHotspotMode = SelectedQuickPreset.Mode == ShareDestinationMode.Hotspot;
        IsLanMode = SelectedQuickPreset.Mode == ShareDestinationMode.Lan;
        CustomPrimaryDns = SelectedQuickPreset.CustomPrimaryDns;
        CustomSecondaryDns = SelectedQuickPreset.CustomSecondaryDns;
        ConsoleModeEnabled = SelectedQuickPreset.ConsoleModeEnabled;
        KillSwitchEnabled = SelectedQuickPreset.KillSwitchEnabled;

        SelectedDnsPreset = DnsPresets.FirstOrDefault(d => d.Key == SelectedQuickPreset.DnsPresetKey) ?? DnsPresets.First();
        if (!string.IsNullOrWhiteSpace(SelectedQuickPreset.LanAdapterId))
        {
            SelectedLanAdapter = LanAdapters.FirstOrDefault(l => l.Id == SelectedQuickPreset.LanAdapterId) ?? SelectedLanAdapter;
        }

        StatusMessage = Loc.IsEnglish
            ? $"Profile \"{SelectedQuickPreset.ProfileName}\" applied."
            : $"پروفایل «{SelectedQuickPreset.ProfileName}» بارگذاری شد.";
    }

    [RelayCommand]
    private void DeleteQuickPreset()
    {
        if (SelectedQuickPreset is null) return;
        string removedName = SelectedQuickPreset.ProfileName;
        SavedPresets.Remove(SelectedQuickPreset);
        SelectedQuickPreset = SavedPresets.FirstOrDefault();
        PersistCurrentSettings();
        StatusMessage = Loc.IsEnglish
            ? $"Profile \"{removedName}\" deleted."
            : $"پروفایل «{removedName}» حذف شد.";
    }

    [RelayCommand]
    private async Task CheckOrInstallUpdateAsync()
    {
        if (_pendingUpdate is { IsUpdateAvailable: true } && !string.IsNullOrWhiteSpace(_pendingUpdate.DownloadUrl))
        {
            IsBusy = true;
            try
            {
                var progress = new Progress<double>(pct =>
                {
                    StatusMessage = Loc.IsEnglish
                        ? $"Downloading update v{_pendingUpdate.LatestVersion}... {pct:F0}%"
                        : $"در حال دانلود نسخه جدید v{_pendingUpdate.LatestVersion}... {pct:F0}%";
                });

                await _updaterService.DownloadAndApplyUpdateAsync(_pendingUpdate.DownloadUrl, progress);
                await StopSharingInternalAsync();
                Application.Current.Shutdown();
            }
            catch (Exception ex)
            {
                StatusMessage = $"Update Error: {ex.Message}";
            }
            finally
            {
                IsBusy = false;
            }
            return;
        }

        UpdateButtonText = Loc.IsEnglish ? "Checking..." : "در حال بررسی...";
        GitHubUpdateInfo info = await _updaterService.CheckForUpdatesAsync();
        if (info.IsUpdateAvailable)
        {
            _pendingUpdate = info;
            IsUpdateAvailable = true;
            UpdateButtonText = Loc.IsEnglish ? $"Install v{info.LatestVersion}" : $"نصب آپدیت v{info.LatestVersion}";
            StatusMessage = Loc.IsEnglish
                ? $"New version v{info.LatestVersion} is available on GitHub! Click to install."
                : $"نسخه جدید v{info.LatestVersion} در گیت‌هاب منتشر شده است! برای بروزرسانی کلیک کنید.";
        }
        else
        {
            IsUpdateAvailable = false;
            UpdateButtonText = Loc.IsEnglish ? "Up to date ✓" : "بروز است ✓";
            StatusMessage = Loc.IsEnglish
                ? "You are running the latest release from GitHub."
                : "برنامه شما آخرین نسخه منتشرشده در گیت‌هاب است.";
        }
    }

    [RelayCommand]
    private void OpenAuthorWebsite()
    {
        Process.Start(new ProcessStartInfo("https://imonz.ir") { UseShellExecute = true });
    }

    private async Task CheckGitHubUpdatesSilentAsync()
    {
        GitHubUpdateInfo info = await _updaterService.CheckForUpdatesAsync();
        if (info.IsUpdateAvailable)
        {
            _pendingUpdate = info;
            IsUpdateAvailable = true;
            UpdateButtonText = Loc.IsEnglish ? $"Update v{info.LatestVersion}" : $"آپدیت جدید v{info.LatestVersion}";
        }
    }

    private void StartBackgroundMonitor()
    {
        _monitorCts = new CancellationTokenSource();
        _ = RunBackgroundMonitorLoopAsync(_monitorCts.Token);
    }

    private async Task RunBackgroundMonitorLoopAsync(CancellationToken ct)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await timer.WaitForNextTickAsync(ct))
        {
            if (!IsSharingActive || SelectedVpn is null)
                continue;

            try
            {
                var (sent, received) = _hotspotAndIcs.GetPrivateAdapterTrafficBytes();
                if (_lastBytesSent > 0 || _lastBytesReceived > 0)
                {
                    double downPerSec = Math.Max(0, (sent - _lastBytesSent) / 2.0);
                    double upPerSec = Math.Max(0, (received - _lastBytesReceived) / 2.0);
                    LiveSpeedText = $"↓ {FormatSpeed(downPerSec)}   ↑ {FormatSpeed(upPerSec)}";
                }
                _lastBytesSent = sent;
                _lastBytesReceived = received;

                if (KillSwitchEnabled)
                {
                    bool alive = await _vpnDetector.VerifyConnectivityAsync(SelectedVpn);
                    if (!alive && !_killSwitchTriggered)
                    {
                        _killSwitchTriggered = true;
                        _hotspotAndIcs.SetKillSwitchBlock(true);
                        StatusMessage = Loc.IsEnglish
                            ? "Kill-Switch Alert: VPN dropped! Outbound traffic blocked to prevent IP leak."
                            : "هشدار Kill-Switch: اتصال VPN قطع شد! اینترنت خروجی برای جلوگیری از لو رفتن IP مسدود شد.";
                    }
                    else if (alive && _killSwitchTriggered)
                    {
                        _killSwitchTriggered = false;
                        _hotspotAndIcs.SetKillSwitchBlock(false);
                        StatusMessage = Loc.IsEnglish
                            ? $"{SelectedVpn.DisplayName} reconnected — sharing resumed."
                            : $"اتصال {SelectedVpn.DisplayName} بازیابی شد — اشتراک‌گذاری اینترنت دوباره برقرار است.";
                    }
                }

                var clients = await _hotspotAndIcs.GetConnectedClientsAsync(IsHotspotMode);
                ConnectedClients.Clear();
                foreach (var c in clients)
                    ConnectedClients.Add(c);
            }
            catch
            {
                // Keep monitor alive
            }
        }
    }

    private static string FormatSpeed(double bytesPerSec)
    {
        if (bytesPerSec >= 1024 * 1024)
            return $"{bytesPerSec / (1024 * 1024):F1} MB/s";
        return $"{bytesPerSec / 1024:F0} KB/s";
    }

    public void ShutdownCleanupSync()
    {
        _monitorCts?.Cancel();
        _hotspotAndIcs.StopAllSharingAsync().GetAwaiter().GetResult();
        _tunBridge.StopBridge();
    }
}
