using System.Diagnostics;
using System.IO;
using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using System.Runtime.InteropServices;
using System.Text;
using NetBridge.Helpers;
using NetBridge.Models;

namespace NetBridge.Services;

/// <summary>
/// Universal VPN & Local Proxy Detector:
/// 1) Detects ANY virtual VPN interface via adapter signatures + Windows IPv4 default route table inspection (GetBestInterface).
/// 2) Maps ANY listening local proxy port (127.0.0.1) to its owning process PID via iphlpapi.dll (GetExtendedTcpTable),
///    extracting its real executable icon and friendly product name automatically—even for unknown VPN/proxy apps.
/// </summary>
public sealed class VpnDetectorService
{
    private static readonly (string ProcessKeyword, string FriendlyName)[] KnownVpnProcesses =
    [
        ("v2rayn", "v2rayN"),
        ("v2ray", "V2Ray Core"),
        ("xray", "Xray Core"),
        ("sing-box", "Sing-Box"),
        ("nekoray", "Nekoray"),
        ("nekobox", "NekoBox"),
        ("hiddify", "Hiddify"),
        ("clash-verge", "Clash Verge"),
        ("mihomo", "Clash Mihomo"),
        ("clash", "Clash"),
        ("karing", "Karing"),
        ("happ", "Happ Proxy"),
        ("v2box", "V2Box"),
        ("amnezia", "AmneziaVPN"),
        ("openvpn", "OpenVPN"),
        ("wireguard", "WireGuard"),
        ("vpnagent", "Cisco AnyConnect"),
        ("csc_ui", "Cisco Secure Client"),
        ("protonvpn", "Proton VPN"),
        ("windscribe", "Windscribe"),
        ("nordvpn", "NordVPN"),
        ("expressvpn", "ExpressVPN"),
        ("surfshark", "Surfshark VPN"),
        ("mullvad", "Mullvad VPN"),
        ("forticlient", "FortiClient VPN"),
        ("outline", "Outline VPN"),
        ("warp-svc", "Cloudflare WARP"),
        ("tailscaled", "Tailscale"),
        ("zerotier", "ZeroTier"),
        ("psiphon", "Psiphon"),
        ("lantern", "Lantern"),
        ("tor", "Tor Proxy"),
        ("proxifier", "Proxifier")
    ];

    private static readonly string[] VpnAdapterKeywords =
    [
        "wintun", "tap-windows", "wireguard", "openvpn", "cisco", "anyconnect",
        "fortinet", "proton", "windscribe", "nordlynx", "outline", "warp",
        "sing-box", "clash", "hiddify", "nekoray", "amnezia", "surfshark",
        "mullvad", "tailscale", "zerotier", "softether", "kerio", "sstp",
        "ikev2", "l2tp", "pptp", "tun", "ppp", "vpn"
    ];

    private static readonly int[] CommonLocalProxyPorts =
    [
        10808, // v2rayN SOCKS5
        10809, // v2rayN HTTP
        2080,  // Nekoray / NekoBox
        7890,  // Clash mixed
        7897,  // Clash Verge mixed
        12334, // Hiddify
        2334,  // Hiddify alt
        1080,  // Standard SOCKS5 / SSH -D / Psiphon
        8080,  // Standard HTTP proxy
        9050,  // Tor SOCKS5
        9150   // Tor Browser SOCKS5
    ];

    public async Task<List<VpnEndpoint>> DetectActiveVpnsAsync(string customProxyHost = "127.0.0.1", int customProxyPort = 0)
    {
        var results = new List<VpnEndpoint>();
        var runningProcesses = GetRunningProcessSnapshot();
        int defaultRouteIfIndex = GetDefaultInternetInterfaceIndex();

        // 1. Detect ANY Virtual Network Adapter (by keyword, PPP type, OR owning the active 0.0.0.0/0 VPN default route)
        foreach (NetworkInterface nic in NetworkInterface.GetAllNetworkInterfaces())
        {
            if (nic.OperationalStatus != OperationalStatus.Up)
                continue;

            if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback ||
                nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel)
                continue;

            if (nic.Name.Equals(TunBridgeService.TunAdapterName, StringComparison.OrdinalIgnoreCase))
                continue;

            string combined = $"{nic.Name} {nic.Description}".ToLowerInvariant();
            if (combined.Contains("virtualbox") || combined.Contains("vmware") ||
                combined.Contains("hyper-v") || combined.Contains("wi-fi direct") ||
                combined.Contains("bluetooth"))
                continue;

            int ifIndex = GetInterfaceIndex(nic);
            bool isPhysicalNic = nic.NetworkInterfaceType is NetworkInterfaceType.Ethernet
                or NetworkInterfaceType.GigabitEthernet
                or NetworkInterfaceType.Wireless80211;

            bool matchesVpnKeyword = VpnAdapterKeywords.Any(k => combined.Contains(k)) ||
                                     nic.NetworkInterfaceType == NetworkInterfaceType.Ppp;

            // Even if a custom/enterprise VPN has an unrecognized name, if it's non-physical and holds the default route, detect it!
            bool ownsDefaultTunnelRoute = !isPhysicalNic && defaultRouteIfIndex > 0 && ifIndex == defaultRouteIfIndex;

            if (!matchesVpnKeyword && !ownsDefaultTunnelRoute)
                continue;

            string? ipv4 = nic.GetIPProperties().UnicastAddresses
                .FirstOrDefault(a => a.Address.AddressFamily == AddressFamily.InterNetwork &&
                                     !IPAddress.IsLoopback(a.Address))
                ?.Address.ToString();

            var matchedProc = MatchProcessForAdapter(combined, runningProcesses);
            string friendlyTitle = matchedProc?.FriendlyName ?? CleanAdapterTitle(nic);

            results.Add(new VpnEndpoint
            {
                Id = $"adapter:{nic.Id}",
                DisplayName = friendlyTitle,
                SubtitleFa = $"آداپتور مجازی ({nic.Name})",
                SubtitleEn = $"Virtual Adapter ({nic.Name})",
                ProcessName = matchedProc?.ProcessName ?? string.Empty,
                ExecutablePath = matchedProc?.ExePath ?? string.Empty,
                AppIcon = IconHelper.GetExecutableIcon(matchedProc?.ExePath),
                Kind = VpnEndpointKind.VirtualAdapter,
                AdapterName = nic.Name,
                AdapterDescription = nic.Description,
                InterfaceId = nic.Id,
                LocalIpAddress = ipv4 ?? string.Empty
            });
        }

        // 2. Detect ANY Adapter-less Local Proxy via TCP Listener PID Mapping (iphlpapi.dll)
        Dictionary<int, int> portToPidMap = GetLocalListeningPortPidMap();
        var candidatePorts = new HashSet<int>(CommonLocalProxyPorts);
        if (customProxyPort > 0)
            candidatePorts.Add(customProxyPort);

        var addedProxyPids = new HashSet<int>();

        foreach (int port in candidatePorts)
        {
            if (!portToPidMap.TryGetValue(port, out int pid) || pid <= 4)
                continue;

            if (customProxyPort != port && addedProxyPids.Contains(pid))
                continue;

            ProcInfo? ownerProc = GetProcessDetailsByPid(pid);
            string scheme = port is 10809 or 8080 ? "http" : "socks5";
            string friendlyName = ownerProc?.FriendlyName ?? $"Local Proxy (:{port})";

            if (results.Any(r => r.Kind == VpnEndpointKind.VirtualAdapter &&
                                 r.DisplayName.Equals(friendlyName, StringComparison.OrdinalIgnoreCase)))
                continue;

            addedProxyPids.Add(pid);
            results.Add(new VpnEndpoint
            {
                Id = $"proxy:{port}",
                DisplayName = friendlyName,
                SubtitleFa = $"پروکسی محلی بدون آداپتور (127.0.0.1:{port})",
                SubtitleEn = $"Adapter-less Local Proxy (127.0.0.1:{port})",
                ProcessName = ownerProc?.ProcessName ?? "proxy",
                ExecutablePath = ownerProc?.ExePath ?? string.Empty,
                AppIcon = IconHelper.GetExecutableIcon(ownerProc?.ExePath),
                Kind = VpnEndpointKind.LocalProxy,
                ProxyHost = string.IsNullOrWhiteSpace(customProxyHost) ? "127.0.0.1" : customProxyHost,
                ProxyPort = port,
                ProxyScheme = scheme
            });
        }

        // 3. Verify real internet connectivity concurrently
        await Task.WhenAll(results.Select(VerifyConnectivityAsync));

        return results
            .OrderByDescending(r => r.IsVerified)
            .ThenBy(r => r.LatencyMs == 0 ? int.MaxValue : r.LatencyMs)
            .ToList();
    }

    public async Task<bool> VerifyConnectivityAsync(VpnEndpoint endpoint)
    {
        try
        {
            var sw = Stopwatch.StartNew();
            if (endpoint.Kind == VpnEndpointKind.LocalProxy)
            {
                bool ok = endpoint.ProxyScheme == "http"
                    ? await ProbeHttpProxyAsync(endpoint.ProxyHost, endpoint.ProxyPort)
                    : await ProbeSocks5ProxyAsync(endpoint.ProxyHost, endpoint.ProxyPort);

                sw.Stop();
                endpoint.IsVerified = ok;
                endpoint.LatencyMs = ok ? (int)Math.Max(1, sw.ElapsedMilliseconds) : 0;
                return ok;
            }
            else
            {
                bool ok = await ProbeInterfaceAsync(endpoint.LocalIpAddress);
                sw.Stop();
                endpoint.IsVerified = ok;
                endpoint.LatencyMs = ok ? (int)Math.Max(1, sw.ElapsedMilliseconds) : 0;
                return ok;
            }
        }
        catch
        {
            endpoint.IsVerified = false;
            endpoint.LatencyMs = 0;
            return false;
        }
    }

    private static async Task<bool> ProbeSocks5ProxyAsync(string host, int port)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(host, port, cts.Token);

        NetworkStream stream = tcp.GetStream();
        await stream.WriteAsync(new byte[] { 0x05, 0x01, 0x00 }, cts.Token);

        byte[] greetingResp = new byte[2];
        int read = await stream.ReadAsync(greetingResp, cts.Token);
        if (read < 2 || greetingResp[0] != 0x05 || greetingResp[1] != 0x00)
            return false;

        byte[] connectReq =
        [
            0x05, 0x01, 0x00, 0x01,
            1, 1, 1, 1,
            0x00, 0x50
        ];
        await stream.WriteAsync(connectReq, cts.Token);

        byte[] connectResp = new byte[10];
        read = await stream.ReadAsync(connectResp, cts.Token);
        return read >= 2 && connectResp[0] == 0x05 && connectResp[1] == 0x00;
    }

    private static async Task<bool> ProbeHttpProxyAsync(string host, int port)
    {
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        using var tcp = new TcpClient();
        await tcp.ConnectAsync(host, port, cts.Token);

        NetworkStream stream = tcp.GetStream();
        byte[] req = Encoding.ASCII.GetBytes("CONNECT 1.1.1.1:443 HTTP/1.1\r\nHost: 1.1.1.1:443\r\n\r\n");
        await stream.WriteAsync(req, cts.Token);

        byte[] buf = new byte[64];
        int read = await stream.ReadAsync(buf, cts.Token);
        if (read <= 0) return false;

        string line = Encoding.ASCII.GetString(buf, 0, read);
        return line.Contains("200", StringComparison.Ordinal);
    }

    private static async Task<bool> ProbeInterfaceAsync(string localIp)
    {
        if (string.IsNullOrWhiteSpace(localIp) || !IPAddress.TryParse(localIp, out var bindIp))
            return false;

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(3));
        using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        socket.Bind(new IPEndPoint(bindIp, 0));
        await socket.ConnectAsync(new IPEndPoint(IPAddress.Parse("1.1.1.1"), 443), cts.Token);
        return socket.Connected;
    }

    private static int GetInterfaceIndex(NetworkInterface nic)
    {
        try
        {
            return nic.GetIPProperties().GetIPv4Properties()?.Index ?? -1;
        }
        catch
        {
            return -1;
        }
    }

    private static int GetDefaultInternetInterfaceIndex()
    {
        try
        {
            uint destAddr = BitConverter.ToUInt32(IPAddress.Parse("1.1.1.1").GetAddressBytes(), 0);
            int res = GetBestInterface(destAddr, out uint bestIfIndex);
            return res == 0 ? (int)bestIfIndex : -1;
        }
        catch
        {
            return -1;
        }
    }

    private static string CleanAdapterTitle(NetworkInterface nic)
    {
        string desc = nic.Description;
        if (desc.Contains("WireGuard", StringComparison.OrdinalIgnoreCase)) return "WireGuard Tunnel";
        if (desc.Contains("OpenVPN", StringComparison.OrdinalIgnoreCase) || desc.Contains("TAP-Windows", StringComparison.OrdinalIgnoreCase)) return "OpenVPN";
        if (desc.Contains("Cisco", StringComparison.OrdinalIgnoreCase)) return "Cisco AnyConnect";
        if (desc.Contains("Proton", StringComparison.OrdinalIgnoreCase)) return "Proton VPN";
        if (desc.Contains("Windscribe", StringComparison.OrdinalIgnoreCase)) return "Windscribe VPN";
        if (desc.Contains("Wintun", StringComparison.OrdinalIgnoreCase)) return $"VPN Tunnel ({nic.Name})";
        return nic.Name;
    }

    private sealed record ProcInfo(string ProcessName, string FriendlyName, string ExePath);

    private static ProcInfo? GetProcessDetailsByPid(int pid)
    {
        try
        {
            using Process proc = Process.GetProcessById(pid);
            string procName = proc.ProcessName;
            string exePath = string.Empty;
            try { exePath = proc.MainModule?.FileName ?? string.Empty; } catch { }

            var knownMatch = KnownVpnProcesses.FirstOrDefault(k =>
                procName.Contains(k.ProcessKeyword, StringComparison.OrdinalIgnoreCase));

            if (knownMatch != default)
                return new ProcInfo(procName, knownMatch.FriendlyName, exePath);

            // Extract real ProductName / FileDescription from any unknown executable automatically!
            if (!string.IsNullOrWhiteSpace(exePath) && File.Exists(exePath))
            {
                var ver = FileVersionInfo.GetVersionInfo(exePath);
                string? product = !string.IsNullOrWhiteSpace(ver.ProductName) ? ver.ProductName.Trim() : ver.FileDescription?.Trim();
                if (!string.IsNullOrWhiteSpace(product))
                    return new ProcInfo(procName, product, exePath);
            }

            return new ProcInfo(procName, procName, exePath);
        }
        catch
        {
            return null;
        }
    }

    private static List<ProcInfo> GetRunningProcessSnapshot()
    {
        var list = new List<ProcInfo>();
        foreach (Process proc in Process.GetProcesses())
        {
            try
            {
                string name = proc.ProcessName;
                var match = KnownVpnProcesses.FirstOrDefault(k =>
                    name.Contains(k.ProcessKeyword, StringComparison.OrdinalIgnoreCase));

                if (match == default)
                    continue;

                string exePath = string.Empty;
                try { exePath = proc.MainModule?.FileName ?? string.Empty; } catch { }

                list.Add(new ProcInfo(name, match.FriendlyName, exePath));
            }
            catch
            {
                // Protected process
            }
            finally
            {
                proc.Dispose();
            }
        }
        return list;
    }

    private static ProcInfo? MatchProcessForAdapter(string adapterLower, List<ProcInfo> procs)
    {
        foreach (var p in procs)
        {
            if (adapterLower.Contains("wireguard") && p.ProcessName.Contains("wireguard", StringComparison.OrdinalIgnoreCase))
                return p;
            if ((adapterLower.Contains("tap") || adapterLower.Contains("openvpn")) && p.ProcessName.Contains("openvpn", StringComparison.OrdinalIgnoreCase))
                return p;
            if (adapterLower.Contains("cisco") && p.ProcessName.Contains("vpn", StringComparison.OrdinalIgnoreCase))
                return p;
            if (adapterLower.Contains("proton") && p.ProcessName.Contains("proton", StringComparison.OrdinalIgnoreCase))
                return p;
            if (adapterLower.Contains("windscribe") && p.ProcessName.Contains("windscribe", StringComparison.OrdinalIgnoreCase))
                return p;
            if (adapterLower.Contains("wintun"))
                return p;
        }
        return null;
    }

    #region Windows iphlpapi.dll Native Interop (Route & TCP PID Table)

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern int GetBestInterface(uint dwDestAddr, out uint pdwBestIfIndex);

    [DllImport("iphlpapi.dll", SetLastError = true)]
    private static extern uint GetExtendedTcpTable(
        IntPtr pTcpTable,
        ref int dwOutBufLen,
        bool sort,
        int ipVersion,
        int tblClass,
        uint reserved = 0);

    [StructLayout(LayoutKind.Sequential)]
    private struct MIB_TCPROW_OWNER_PID
    {
        public uint dwState;
        public uint dwLocalAddr;
        public uint dwLocalPort;
        public uint dwRemoteAddr;
        public uint dwRemotePort;
        public uint dwOwningPid;
    }

    private static Dictionary<int, int> GetLocalListeningPortPidMap()
    {
        var map = new Dictionary<int, int>();
        const int AF_INET = 2;
        const int TCP_TABLE_OWNER_PID_LISTENER = 3;

        int bufferSize = 0;
        GetExtendedTcpTable(IntPtr.Zero, ref bufferSize, true, AF_INET, TCP_TABLE_OWNER_PID_LISTENER);
        if (bufferSize <= 0) return map;

        IntPtr tcpTablePtr = Marshal.AllocHGlobal(bufferSize);
        try
        {
            uint ret = GetExtendedTcpTable(tcpTablePtr, ref bufferSize, true, AF_INET, TCP_TABLE_OWNER_PID_LISTENER);
            if (ret != 0) return map;

            int numEntries = Marshal.ReadInt32(tcpTablePtr);
            IntPtr rowPtr = IntPtr.Add(tcpTablePtr, 4);
            int rowSize = Marshal.SizeOf<MIB_TCPROW_OWNER_PID>();

            for (int i = 0; i < numEntries; i++)
            {
                var row = Marshal.PtrToStructure<MIB_TCPROW_OWNER_PID>(rowPtr);
                int port = (ushort)IPAddress.NetworkToHostOrder((short)row.dwLocalPort);
                map.TryAdd(port, (int)row.dwOwningPid);
                rowPtr = IntPtr.Add(rowPtr, rowSize);
            }
        }
        finally
        {
            Marshal.FreeHGlobal(tcpTablePtr);
        }
        return map;
    }

    #endregion
}
