using System.Drawing;
using System.IO;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace NetBridge.Helpers;

public static class IconHelper
{
    private static readonly Dictionary<string, ImageSource?> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static ImageSource? GetExecutableIcon(string? executablePath)
    {
        if (string.IsNullOrWhiteSpace(executablePath) || !File.Exists(executablePath))
            return null;

        if (Cache.TryGetValue(executablePath, out var cached))
            return cached;

        try
        {
            using Icon? icon = Icon.ExtractAssociatedIcon(executablePath);
            if (icon is null)
            {
                Cache[executablePath] = null;
                return null;
            }

            ImageSource imageSource = Imaging.CreateBitmapSourceFromHIcon(
                icon.Handle,
                Int32Rect.Empty,
                BitmapSizeOptions.FromEmptyOptions());
            imageSource.Freeze();

            Cache[executablePath] = imageSource;
            return imageSource;
        }
        catch
        {
            Cache[executablePath] = null;
            return null;
        }
    }

    public static Icon LoadEmbeddedAppIcon()
    {
        try
        {
            var uri = new Uri("pack://application:,,,/Assets/app.ico", UriKind.Absolute);
            var streamInfo = Application.GetResourceStream(uri);
            if (streamInfo is not null)
            {
                return new Icon(streamInfo.Stream);
            }
        }
        catch
        {
            // Fallback
        }
        return SystemIcons.Shield;
    }
}
