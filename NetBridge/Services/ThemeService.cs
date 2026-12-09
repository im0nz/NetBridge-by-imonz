using System.Windows;
using Wpf.Ui.Appearance;

namespace NetBridge.Services;

public sealed record ThemeOption(
    string Key,
    string NameFa,
    string NameEn,
    string AccentHex,
    bool IsLightTheme = false)
{
    public string DisplayName => LocalizationService.Instance.IsEnglish ? NameEn : NameFa;
}

public static class ThemeService
{
    public static List<ThemeOption> AvailableThemes { get; } =
    [
        new("ObsidianGreen", "سبز ترمینالی (پیش‌فرض)", "Obsidian Green", "#00E676", false),
        new("OceanBlue", "آبی اقیانوسی", "Ocean Blue", "#38BDF8", false),
        new("CreamNavy", "سرمه‌ای و کرمی کلاسیک", "Cream & Navy", "#191970", true),
        new("CyberPurple", "بنفش نئونی", "Cyber Purple", "#A855F7", false)
    ];

    public static void ApplyTheme(string themeKey)
    {
        ThemeOption selected = AvailableThemes.FirstOrDefault(t =>
            t.Key.Equals(themeKey, StringComparison.OrdinalIgnoreCase)) ?? AvailableThemes[0];

        try
        {
            ApplicationThemeManager.Apply(selected.IsLightTheme ? ApplicationTheme.Light : ApplicationTheme.Dark);
        }
        catch
        {
            // Safe fallback if called before window initialization
        }

        var uri = new Uri($"pack://application:,,,/Themes/{selected.Key}.xaml", UriKind.Absolute);
        var newDict = new ResourceDictionary { Source = uri };

        var merged = Application.Current.Resources.MergedDictionaries;
        var existing = merged.FirstOrDefault(d =>
            d.Source is not null && d.Source.OriginalString.Contains("/Themes/", StringComparison.OrdinalIgnoreCase));

        if (existing is not null)
            merged.Remove(existing);

        merged.Add(newDict);
    }
}
