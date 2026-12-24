using SkiaSharp;

namespace Probe.Desktop;

/// 16 erzeugte Testfolien in Größe und Schärfe der jetzigen App (1280 px breit, JPEG 75, dort im Mittel 89 KB).
static class Deck
{
    public const int Count = 16;

    public static byte[] Slide(int number)
    {
        using var bitmap = new SKBitmap(1280, 720);
        using var canvas = new SKCanvas(bitmap);
        using var paint = new SKPaint { IsAntialias = true };
        paint.Shader = SKShader.CreateLinearGradient(new(0, 0), new(1280, 720), [SKColor.FromHsv(number * 22, 45, 95), SKColor.FromHsv(number * 22 + 40, 60, 60)], SKShaderTileMode.Clamp);
        canvas.DrawRect(0, 0, 1280, 720, paint);
        paint.Shader = null;
        var random = new Random(number);
        for (var i = 0; i < 260; i++)   // Unruhe wie in Fotos, damit die Dateigröße stimmt
        {
            paint.Color = SKColor.FromHsv(random.Next(360), 40, 90, 60);
            canvas.DrawCircle(random.Next(1280), random.Next(720), random.Next(6, 60), paint);
        }
        paint.Color = SKColors.White;
        using var large = new SKFont(SKTypeface.Default, 260);
        using var small = new SKFont(SKTypeface.Default, 40);
        canvas.DrawText($"{number}", 80, 330, large, paint);
        for (var i = 0; i < 6; i++) canvas.DrawText($"Testfolie {number}, Zeile {i + 1}: Folienheld-Probe ohne echte Daten", 80, 430 + i * 48, small, paint);
        using var image = SKImage.FromBitmap(bitmap);
        using var jpeg = image.Encode(SKEncodedImageFormat.Jpeg, 75);
        return jpeg.ToArray();
    }
}
