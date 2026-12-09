using System.Diagnostics;
using System.IO;
using System.Text.Json;
using NetBridge.Models;

namespace NetBridge.Services;

public sealed class SettingsAndStartupService
{
    private static readonly string AppDataDir = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.CommonApplicationData),
        "NetBridge_imonz");

    private static readonly string SettingsPath = Path.Combine(AppDataDir, "settings.json");
    private static readonly string RecoveryPath = Path.Combine(AppDataDir, "recovery_state.json");
    private const string ScheduledTaskName = "NetBridge_imonz_AutoStart";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNameCaseInsensitive = true
    };

    public SettingsAndStartupService()
    {
        Directory.CreateDirectory(AppDataDir);
    }

    public string GetDataDirectory() => AppDataDir;

    public AppSettings LoadSettings()
    {
        try
        {
            if (File.Exists(SettingsPath))
            {
                string json = File.ReadAllText(SettingsPath);
                return JsonSerializer.Deserialize<AppSettings>(json, JsonOptions) ?? new AppSettings();
            }
        }
        catch
        {
            // Fallback
        }
        return new AppSettings();
    }

    public void SaveSettings(AppSettings settings)
    {
        try
        {
            Directory.CreateDirectory(AppDataDir);
            string json = JsonSerializer.Serialize(settings, JsonOptions);
            File.WriteAllText(SettingsPath, json);
        }
        catch
        {
            // Ignore
        }
    }

    public RecoveryState? LoadRecoveryState()
    {
        try
        {
            if (File.Exists(RecoveryPath))
            {
                string json = File.ReadAllText(RecoveryPath);
                return JsonSerializer.Deserialize<RecoveryState>(json, JsonOptions);
            }
        }
        catch
        {
            // Ignore
        }
        return null;
    }

    public void SaveRecoveryState(RecoveryState state)
    {
        try
        {
            Directory.CreateDirectory(AppDataDir);
            string json = JsonSerializer.Serialize(state, JsonOptions);
            File.WriteAllText(RecoveryPath, json);
        }
        catch
        {
            // Ignore
        }
    }

    public void ClearRecoveryState()
    {
        try
        {
            if (File.Exists(RecoveryPath))
                File.Delete(RecoveryPath);
        }
        catch
        {
            // Ignore
        }
    }

    public void SetStartWithWindows(bool enable)
    {
        try
        {
            if (enable)
            {
                string? exePath = Environment.ProcessPath;
                if (string.IsNullOrWhiteSpace(exePath)) return;

                RunSchtasks($"/create /tn \"{ScheduledTaskName}\" /tr \"\\\"{exePath}\\\" --minimized\" /sc onlogon /rl highest /f");
            }
            else
            {
                RunSchtasks($"/delete /tn \"{ScheduledTaskName}\" /f");
            }
        }
        catch
        {
            // Ignore
        }
    }

    private static void RunSchtasks(string arguments)
    {
        using var proc = new Process
        {
            StartInfo = new ProcessStartInfo
            {
                FileName = "schtasks.exe",
                Arguments = arguments,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            }
        };
        proc.Start();
        proc.WaitForExit(4000);
    }
}
