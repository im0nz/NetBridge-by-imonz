using System.Diagnostics;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text.RegularExpressions;
using NetBridge.Models;
using Windows.Networking.Connectivity;
using Windows.Networking.NetworkOperators;

namespace NetBridge.Services;

public sealed class HotspotAndIcsService
{
    private readonly SettingsAndStartupService _settingsService;
    private const string KillSwitchFirewallRuleName = "NetBridge_imonz_KillSwitch_Block";

    public string ActivePrivateAdapterName { get; private set; } = string.Empty;

    public HotspotAndIcsService(SettingsAndStartupService settingsService)
    {
        _settingsService = settingsService;
    }

    public List<NetworkAdapterItem> GetPhysicalEthernetAdapters()
    {
        var list = new List<NetworkAdapterItem>();
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.NetworkInterfaceType != NetworkInterfaceType.Ethernet &&
                nic.NetworkInterfaceType != NetworkInterfaceType.GigabitEthernet)
                continue;

            string desc = nic.Description.ToLowerInvariant();
            if (desc.Contains("wintun") || desc.Contains("tap-") || desc.Contains("virtual") ||
                desc.Contains("vmware") || desc.Contains("hyper-v") || desc.Contains("wi-fi direct"))
                continue;

            string ip = nic.GetIPProperties().UnicastAddresses
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork)
                ?.Address.ToString() ?? "No IP";

            list.Add(new NetworkAdapterItem
            {
                Id = nic.Id,
                Name = nic.Name,
                Description = nic.Description,
                IpAddress = ip,
                IsWireless = false,
                IsUp = nic.OperationalStatus == OperationalStatus.Up
            });
        }
        return list;
    }

    public async Task StartHotspotSharingAsync(
        string publicVpnAdapterName,
        string ssid,
        string password,
        DnsPreset? dnsPreset,
        string customPrimaryDns,
        string customSecondaryDns,
        bool consoleMode,
        CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(ssid))
            throw new ArgumentException("نام هات‌اسپات (SSID) نمی‌تواند خالی باشد.");

        if (string.IsNullOrWhiteSpace(password) || password.Length < 8)
            throw new ArgumentException("رمز عبور هات‌اسپات باید حداقل ۸ کاراکتر باشد.");

        DisableAllIcsMappings();

        ConnectionProfile? profile = NetworkInformation.GetInternetConnectionProfile();
        if (profile is null)
            throw new InvalidOperationException("اتصال اینترنت فعال در ویندوز شناسایی نشد.");

        var tetheringManager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);

        if (tetheringManager.TetheringOperationalState == TetheringOperationalState.On)
        {
            await tetheringManager.StopTetheringAsync();
            await Task.Delay(1000, ct);
        }

        var config = new NetworkOperatorTetheringAccessPointConfiguration
        {
            Ssid = ssid.Trim(),
            Passphrase = password
        };

        await tetheringManager.ConfigureAccessPointAsync(config);
        NetworkOperatorTetheringOperationResult result = await tetheringManager.StartTetheringAsync();

        if (result.Status != TetheringOperationStatus.Success)
        {
            throw new InvalidOperationException($"روشن کردن هات‌اسپات ویندوز ناموفق بود ({result.Status}).");
        }

        string? hotspotAdapterName = await WaitForHotspotVirtualAdapterAsync(ct);
        if (string.IsNullOrWhiteSpace(hotspotAdapterName))
            throw new InvalidOperationException("آداپتور مجازی هات‌اسپات ویندوز شناسایی نشد.");

        EnableIcs(publicVpnAdapterName, hotspotAdapterName);
        ActivePrivateAdapterName = hotspotAdapterName;

        await ApplyDnsAndConsoleOptimizationsAsync(
            publicVpnAdapterName,
            hotspotAdapterName,
            dnsPreset,
            customPrimaryDns,
            customSecondaryDns,
            consoleMode);

        _settingsService.SaveRecoveryState(new RecoveryState
        {
            IsDirty = true,
            PublicAdapterName = publicVpnAdapterName,
            PrivateAdapterName = hotspotAdapterName,
            HotspotWasStarted = true,
            TimestampUtc = DateTime.UtcNow
        });
    }

    public async Task StartLanSharingAsync(
        string publicVpnAdapterName,
        string targetLanAdapterId,
        DnsPreset? dnsPreset,
        string customPrimaryDns,
        string customSecondaryDns,
        bool consoleMode)
    {
        NetworkInterface? targetNic = NetworkInterface.GetAllNetworkInterfaces()
            .FirstOrDefault(n => n.Id.Equals(targetLanAdapterId, StringComparison.OrdinalIgnoreCase));

        if (targetNic is null)
            throw new InvalidOperationException("کارت شبکه LAN انتخاب‌شده یافت نشد.");

        DisableAllIcsMappings();
        EnableIcs(publicVpnAdapterName, targetNic.Name);
        ActivePrivateAdapterName = targetNic.Name;

        await ApplyDnsAndConsoleOptimizationsAsync(
            publicVpnAdapterName,
            targetNic.Name,
            dnsPreset,
            customPrimaryDns,
            customSecondaryDns,
            consoleMode);

        _settingsService.SaveRecoveryState(new RecoveryState
        {
            IsDirty = true,
            PublicAdapterName = publicVpnAdapterName,
            PrivateAdapterName = targetNic.Name,
            HotspotWasStarted = false,
            TimestampUtc = DateTime.UtcNow
        });
    }

    public async Task StopAllSharingAsync()
    {
        try
        {
            SetKillSwitchBlock(false);

            RecoveryState? state = _settingsService.LoadRecoveryState();
            if (state is not null && !string.IsNullOrWhiteSpace(state.PrivateAdapterName))
            {
                await RunNetshAsync($"interface ipv4 set dnsservers name=\"{state.PrivateAdapterName}\" source=dhcp");
                await RunNetshAsync($"interface ipv4 set subinterface \"{state.PrivateAdapterName}\" mtu=1500 store=persistent");
            }

            DisableAllIcsMappings();
            ActivePrivateAdapterName = string.Empty;

            ConnectionProfile? profile = NetworkInformation.GetInternetConnectionProfile();
            if (profile is not null)
            {
                var tetheringManager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
                if (tetheringManager.TetheringOperationalState == TetheringOperationalState.On)
                {
                    await tetheringManager.StopTetheringAsync();
                }
            }
        }
        catch
        {
            // Best-effort cleanup
        }
        finally
        {
            _settingsService.ClearRecoveryState();
        }
    }

    public async Task RecoverIfDirtyOnStartupAsync()
    {
        RecoveryState? state = _settingsService.LoadRecoveryState();
        if (state is { IsDirty: true })
        {
            await StopAllSharingAsync();
        }
    }

    public void SetKillSwitchBlock(bool block)
    {
        try
        {
            RunNetshSync($"advfirewall firewall delete rule name=\"{KillSwitchFirewallRuleName}\"");
            if (block)
            {
                RunNetshSync(
                    $"advfirewall firewall add rule name=\"{KillSwitchFirewallRuleName}\" dir=out action=block remoteip=any localip=192.168.137.0/24 enable=yes");
            }
        }
        catch
        {
            // Ignore
        }
    }

    public (long BytesSent, long BytesReceived) GetPrivateAdapterTrafficBytes()
    {
        if (string.IsNullOrWhiteSpace(ActivePrivateAdapterName))
            return (0, 0);

        try
        {
            var nic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.Name.Equals(ActivePrivateAdapterName, StringComparison.OrdinalIgnoreCase));

            if (nic is null) return (0, 0);
            var stats = nic.GetIPv4Statistics();
            return (stats.BytesSent, stats.BytesReceived);
        }
        catch
        {
            return (0, 0);
        }
    }

    public async Task<List<ConnectedClientInfo>> GetConnectedClientsAsync(bool isHotspot)
    {
        var clients = new List<ConnectedClientInfo>();

        try
        {
            if (isHotspot)
            {
                ConnectionProfile? profile = NetworkInformation.GetInternetConnectionProfile();
                if (profile is not null)
                {
                    var manager = NetworkOperatorTetheringManager.CreateFromConnectionProfile(profile);
                    foreach (var client in manager.GetTetheringClients())
                    {
                        string ip = client.HostNames.FirstOrDefault()?.CanonicalName ?? "192.168.137.x";
                        clients.Add(new ConnectedClientInfo
                        {
                            IpAddress = ip,
                            MacAddress = client.MacAddress ?? "-",
                            HostName = client.HostNames.FirstOrDefault()?.DisplayName ?? "Wi-Fi Client",
                            ConnectionType = "Wi-Fi Hotspot"
                        });
                    }
                }
            }

            if (clients.Count == 0)
            {
                string arpOutput = await RunCommandWithOutputAsync("arp.exe", "-a");
                foreach (Match match in Regex.Matches(arpOutput, @"(192\.168\.137\.(\d+))\s+([0-9a-fA-F\-]{17})\s+dynamic"))
                {
                    string ip = match.Groups[1].Value;
                    string lastOctet = match.Groups[2].Value;
                    if (lastOctet is "1" or "255") continue;

                    clients.Add(new ConnectedClientInfo
                    {
                        IpAddress = ip,
                        MacAddress = match.Groups[3].Value.ToUpperInvariant(),
                        HostName = isHotspot ? "Wi-Fi Device" : "LAN Device",
                        ConnectionType = isHotspot ? "Wi-Fi" : "LAN"
                    });
                }
            }
        }
        catch
        {
            // Ignore
        }

        return clients;
    }

    private static async Task<string?> WaitForHotspotVirtualAdapterAsync(CancellationToken ct)
    {
        for (int i = 0; i < 12; i++)
        {
            ct.ThrowIfCancellationRequested();
            var nic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n =>
                    n.OperationalStatus == OperationalStatus.Up &&
                    (n.Description.Contains("Wi-Fi Direct Virtual Adapter", StringComparison.OrdinalIgnoreCase) ||
                     n.Name.StartsWith("Local Area Connection*", StringComparison.OrdinalIgnoreCase)));

            if (nic is not null)
                return nic.Name;

            await Task.Delay(500, ct);
        }
        return null;
    }

    private async Task ApplyDnsAndConsoleOptimizationsAsync(
        string publicAdapterName,
        string privateAdapterName,
        DnsPreset? dnsPreset,
        string customPrimaryDns,
        string customSecondaryDns,
        bool consoleMode)
    {
        if (dnsPreset is not null && !dnsPreset.IsDefault)
        {
            string p1 = dnsPreset.IsCustom ? customPrimaryDns.Trim() : dnsPreset.PrimaryDns;
            string p2 = dnsPreset.IsCustom ? customSecondaryDns.Trim() : dnsPreset.SecondaryDns;

            if (!string.IsNullOrWhiteSpace(p1))
            {
                await RunNetshAsync($"interface ipv4 set dnsservers name=\"{privateAdapterName}\" static {p1} primary validate=no");
                if (!string.IsNullOrWhiteSpace(p2))
                {
                    await RunNetshAsync($"interface ipv4 add dnsservers name=\"{privateAdapterName}\" {p2} index=2 validate=no");
                }
            }
        }

        if (consoleMode)
        {
            await RunNetshAsync($"interface ipv4 set subinterface \"{publicAdapterName}\" mtu=1420 store=active");
            await RunNetshAsync($"interface ipv4 set subinterface \"{privateAdapterName}\" mtu=1450 store=active");
            await RunNetshAsync("advfirewall firewall set rule group=\"Network Discovery\" new enable=Yes");
            await RunCommandWithOutputAsync("sc.exe", "start upnphost");
        }
    }

    private static void EnableIcs(string publicAdapterName, string privateAdapterName)
    {
        Type? hnetType = Type.GetTypeFromProgID("HNetCfg.HNetShare");
        if (hnetType is null)
            throw new PlatformNotSupportedException("سرویس Internet Connection Sharing (ICS) در این نسخه ویندوز فعال نیست.");

        dynamic? netShare = Activator.CreateInstance(hnetType);
        if (netShare is null)
            throw new InvalidOperationException("ایجاد نمونه HNetShare ناموفق بود.");

        try
        {
            dynamic connections = netShare.EnumEveryConnection;
            dynamic? publicProps = null;
            dynamic? privateProps = null;

            foreach (dynamic item in connections)
            {
                dynamic props = netShare.NetConnectionProps(item);
                string name = (string)props.Name;

                if (name.Equals(publicAdapterName, StringComparison.OrdinalIgnoreCase))
                    publicProps = item;
                else if (name.Equals(privateAdapterName, StringComparison.OrdinalIgnoreCase))
                    privateProps = item;
            }

            if (publicProps is null)
                throw new InvalidOperationException($"کارت شبکه مبدا ({publicAdapterName}) در لیست ICS ویندوز پیدا نشد.");

            if (privateProps is null)
                throw new InvalidOperationException($"کارت شبکه مقصد ({privateAdapterName}) در لیست ICS ویندوز پیدا نشد.");

            dynamic publicConfig = netShare.INetSharingConfigurationForINetConnection(publicProps);
            dynamic privateConfig = netShare.INetSharingConfigurationForINetConnection(privateProps);

            publicConfig.EnableSharing(0);
            privateConfig.EnableSharing(1);
        }
        finally
        {
            if (Marshal.IsComObject(netShare))
                Marshal.ReleaseComObject(netShare);
        }
    }

    private static void DisableAllIcsMappings()
    {
        try
        {
            Type? hnetType = Type.GetTypeFromProgID("HNetCfg.HNetShare");
            if (hnetType is null) return;

            dynamic? netShare = Activator.CreateInstance(hnetType);
            if (netShare is null) return;

            try
            {
                foreach (dynamic item in netShare.EnumEveryConnection)
                {
                    dynamic config = netShare.INetSharingConfigurationForINetConnection(item);
                    if ((bool)config.SharingEnabled)
                    {
                        config.DisableSharing();
                    }
                }
            }
            finally
            {
                if (Marshal.IsComObject(netShare))
                    Marshal.ReleaseComObject(netShare);
            }
        }
        catch
        {
            // Ignore
        }
    }

    private static async Task RunNetshAsync(string arguments)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "netsh.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        proc.Start();
        await proc.WaitForExitAsync();
    }

    private static void RunNetshSync(string arguments)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "netsh.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true
            }
        };
        proc.Start();
        proc.WaitForExit(3000);
    }

    private static async Task<string> RunCommandWithOutputAsync(string fileName, string arguments)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = fileName,
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true
            }
        };
        proc.Start();
        string output = await proc.StandardOutput.ReadToEndAsync();
        await proc.WaitForExitAsync();
        return output;
    }
}
