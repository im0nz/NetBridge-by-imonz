using System.Diagnostics;
using System.IO;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Text.Json;

namespace NetBridge.Services;

public sealed record GitHubUpdateInfo(
    bool IsUpdateAvailable,
    string LatestVersion,
    string DownloadUrl,
    string ReleaseNotes);

public sealed class GitHubUpdaterService
{
    private const string LatestReleaseApiUrl = "https://api.github.com/repos/imonz/NetBridge/releases/latest";
    private readonly HttpClient _httpClient;

    public GitHubUpdaterService()
    {
        _httpClient = new HttpClient
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        _httpClient.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("NetBridge-imonz", "1.2"));
        _httpClient.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
    }

    public static string GetCurrentVersionString()
    {
        Version? v = Assembly.GetExecutingAssembly().GetName().Version;
        return v is null ? "1.2.0" : $"{v.Major}.{v.Minor}.{v.Build}";
    }

    public async Task<GitHubUpdateInfo> CheckForUpdatesAsync(CancellationToken ct = default)
    {
        try
        {
            using HttpResponseMessage response = await _httpClient.GetAsync(LatestReleaseApiUrl, ct);
            if (!response.IsSuccessStatusCode)
                return new GitHubUpdateInfo(false, GetCurrentVersionString(), string.Empty, string.Empty);

            string json = await response.Content.ReadAsStringAsync(ct);
            using JsonDocument doc = JsonDocument.Parse(json);
            JsonElement root = doc.RootElement;

            string tagName = root.GetProperty("tag_name").GetString() ?? "v1.1.0";
            string cleanTag = tagName.TrimStart('v', 'V');
            string body = root.TryGetProperty("body", out var bodyEl) ? bodyEl.GetString() ?? string.Empty : string.Empty;

            string downloadUrl = string.Empty;
            if (root.TryGetProperty("assets", out JsonElement assetsEl) && assetsEl.ValueKind == JsonValueKind.Array)
            {
                foreach (JsonElement asset in assetsEl.EnumerateArray())
                {
                    string assetName = asset.GetProperty("name").GetString() ?? string.Empty;
                    if (assetName.EndsWith(".exe", StringComparison.OrdinalIgnoreCase))
                    {
                        downloadUrl = asset.GetProperty("browser_download_url").GetString() ?? string.Empty;
                        break;
                    }
                }
            }

            bool isNewer = Version.TryParse(cleanTag, out Version? latestVer) &&
                           Version.TryParse(GetCurrentVersionString(), out Version? currentVer) &&
                           latestVer > currentVer &&
                           !string.IsNullOrWhiteSpace(downloadUrl);

            return new GitHubUpdateInfo(isNewer, cleanTag, downloadUrl, body);
        }
        catch
        {
            return new GitHubUpdateInfo(false, GetCurrentVersionString(), string.Empty, string.Empty);
        }
    }

    public async Task DownloadAndApplyUpdateAsync(string downloadUrl, IProgress<double>? progress = null, CancellationToken ct = default)
    {
        string? currentExePath = Environment.ProcessPath;
        if (string.IsNullOrWhiteSpace(currentExePath) || string.IsNullOrWhiteSpace(downloadUrl))
            throw new InvalidOperationException("مسیر فایل اجرایی فعلی برای آپدیت قابل تشخیص نیست.");

        string tempDir = Path.Combine(Path.GetTempPath(), "NetBridge_imonz_Update");
        Directory.CreateDirectory(tempDir);

        string downloadedExe = Path.Combine(tempDir, "NetBridge_new.exe");
        string updaterBat = Path.Combine(tempDir, "apply_update.bat");

        using (HttpResponseMessage resp = await _httpClient.GetAsync(downloadUrl, HttpCompletionOption.ResponseHeadersRead, ct))
        {
            resp.EnsureSuccessStatusCode();
            long? totalBytes = resp.Content.Headers.ContentLength;

            await using Stream contentStream = await resp.Content.ReadAsStreamAsync(ct);
            await using var fileStream = new FileStream(downloadedExe, FileMode.Create, FileAccess.Write, FileShare.None);

            byte[] buffer = new byte[81920];
            long totalRead = 0;
            int bytesRead;

            while ((bytesRead = await contentStream.ReadAsync(buffer, ct)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct);
                totalRead += bytesRead;

                if (totalBytes is > 0)
                {
                    progress?.Report((double)totalRead / totalBytes.Value * 100.0);
                }
            }
        }

        int currentPid = Environment.ProcessId;
        string script = string.Join(Environment.NewLine,
            "@echo off",
            "timeout /t 2 /nobreak >nul",
            ":waitloop",
            $"tasklist /FI \"PID eq {currentPid}\" | find \"{currentPid}\" >nul",
            "if not errorlevel 1 (",
            "    timeout /t 1 /nobreak >nul",
            "    goto waitloop",
            ")",
            $"move /Y \"{downloadedExe}\" \"{currentExePath}\" >nul",
            $"start \"\" \"{currentExePath}\"",
            "del \"%~f0\"");

        await File.WriteAllTextAsync(updaterBat, script, ct);

        Process.Start(new ProcessStartInfo
        {
            FileName = "cmd.exe",
            Arguments = $"/c \"{updaterBat}\"",
            UseShellExecute = false,
            CreateNoWindow = true
        });
    }
}
