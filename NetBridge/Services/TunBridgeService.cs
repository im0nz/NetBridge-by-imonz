using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Reflection;

namespace NetBridge.Services;

public sealed class TunBridgeService : IDisposable
{
    public const string TunAdapterName = "NetBridge-TUN";
    private readonly string _binDir;
    private Process? _tunProcess;

    public bool IsRunning => _tunProcess is { HasExited: false };

    public TunBridgeService(SettingsAndStartupService settingsService)
    {
        _binDir = Path.Combine(settingsService.GetDataDirectory(), "bin");
        Directory.CreateDirectory(_binDir);
    }

    public async Task<string> StartBridgeAsync(string proxyScheme, string proxyHost, int proxyPort, CancellationToken ct = default)
    {
        StopBridge();

        string wintunPath = Path.Combine(_binDir, "wintun.dll");
        string tun2socksPath = Path.Combine(_binDir, "tun2socks.exe");

        ExtractOrLocateBinary("NetBridge.Resources.wintun.dll", wintunPath);
        ExtractOrLocateBinary("NetBridge.Resources.tun2socks.exe", tun2socksPath);

        if (!File.Exists(wintunPath) || !File.Exists(tun2socksPath))
        {
            throw new FileNotFoundException(
                "فایل‌های هسته تونل مجازی (wintun.dll و tun2socks.exe) یافت نشدند. اسکریپت fetch-binaries.ps1 را اجرا کنید یا آن‌ها را کنار برنامه بگذارید.");
        }

        string proxyUrl = $"{proxyScheme}://{proxyHost}:{proxyPort}";
        string args = $"-device wintun://{TunAdapterName} -proxy {proxyUrl} -loglevel silent";

        _tunProcess = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = tun2socksPath,
                Arguments = args,
                WorkingDirectory = _binDir,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            },
            EnableRaisingEvents = true
        };

        _tunProcess.Start();

        NetworkInterface? tunNic = null;
        for (int i = 0; i < 16; i++)
        {
            ct.ThrowIfCancellationRequested();
            await Task.Delay(500, ct);

            tunNic = NetworkInterface.GetAllNetworkInterfaces()
                .FirstOrDefault(n => n.Name.Equals(TunAdapterName, StringComparison.OrdinalIgnoreCase) &&
                                     n.OperationalStatus == OperationalStatus.Up);

            if (tunNic is not null)
                break;
        }

        if (tunNic is null)
        {
            StopBridge();
            throw new InvalidOperationException("ساخت کارت شبکه مجازی NetBridge-TUN ناموفق بود. برنامه را با دسترسی Administrator اجرا کنید.");
        }

        await RunNetshAsync($"interface ipv4 set address name=\"{TunAdapterName}\" static 198.18.0.1 255.255.255.0");
        await RunNetshAsync($"interface ipv4 set interface \"{TunAdapterName}\" metric=500");

        return TunAdapterName;
    }

    public void StopBridge()
    {
        try
        {
            if (_tunProcess is not null)
            {
                if (!_tunProcess.HasExited)
                {
                    _tunProcess.Kill(entireProcessTree: true);
                    _tunProcess.WaitForExit(2000);
                }
                _tunProcess.Dispose();
                _tunProcess = null;
            }

            foreach (var p in Process.GetProcessesByName("tun2socks"))
            {
                try { p.Kill(); } catch { }
                finally { p.Dispose(); }
            }
        }
        catch
        {
            // Best-effort cleanup
        }
    }

    private static void ExtractOrLocateBinary(string resourceName, string targetPath)
    {
        string appDirCandidate = Path.Combine(AppContext.BaseDirectory, Path.GetFileName(targetPath));
        if (File.Exists(appDirCandidate))
        {
            File.Copy(appDirCandidate, targetPath, overwrite: true);
            return;
        }

        Assembly asm = Assembly.GetExecutingAssembly();
        using Stream? stream = asm.GetManifestResourceStream(resourceName);
        if (stream is null)
            return;

        if (File.Exists(targetPath) && new FileInfo(targetPath).Length == stream.Length)
            return;

        using var fs = new FileStream(targetPath, FileMode.Create, FileAccess.Write, FileShare.Read);
        stream.CopyTo(fs);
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

    public void Dispose() => StopBridge();
}
