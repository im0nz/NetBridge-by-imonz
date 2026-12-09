using System.IO;
using System.Windows.Media.Imaging;
using QRCoder;

namespace NetBridge.Services;

public sealed class QrCodeService
{
    public BitmapImage? GenerateWifiQrCode(string ssid, string password)
    {
        if (string.IsNullOrWhiteSpace(ssid))
            return null;

        try
        {
            var auth = string.IsNullOrEmpty(password)
                ? PayloadGenerator.WiFi.Authentication.nopass
                : PayloadGenerator.WiFi.Authentication.WPA;

            var generator = new PayloadGenerator.WiFi(ssid, password ?? string.Empty, auth);
            string payload = generator.ToString();

            using var qrGenerator = new QRCodeGenerator();
            using QRCodeData qrCodeData = qrGenerator.CreateQrCode(payload, QRCodeGenerator.ECCLevel.M);
            using var qrCode = new PngByteQRCode(qrCodeData);
            byte[] pngBytes = qrCode.GetGraphic(10);

            using var ms = new MemoryStream(pngBytes);
            var bitmap = new BitmapImage();
            bitmap.BeginInit();
            bitmap.CacheOption = BitmapCacheOption.OnLoad;
            bitmap.StreamSource = ms;
            bitmap.EndInit();
            bitmap.Freeze();
            return bitmap;
        }
        catch
        {
            return null;
        }
    }
}
