using Avalonia;
using Avalonia.Controls;
using Avalonia.Media;
using QRCoder;

namespace Folienheld;

/// Zeichnet einen QR-Code. Immer dunkel auf hell, auch im dunklen Modus, denn umgekehrt lesen ihn nicht alle Kameras.
sealed class QrCode : Control
{
    List<System.Collections.BitArray>? rows;

    public string? Text
    {
        get;
        set
        {
            if (field == value) return;
            field = value;
            using var data = value is null ? null : QRCodeGenerator.GenerateQrCode(value, QRCodeGenerator.ECCLevel.M);
            rows = data?.ModuleMatrix;   // samt dem hellen Rand, den der Code ringsum braucht
            InvalidateVisual();
        }
    }

    public override void Render(DrawingContext g)
    {
        g.DrawRectangle(Brushes.White, null, new(Bounds.Size), 12, 12);
        if (rows is null) return;
        // Ganze Bildpunkte, sonst entstehen zwischen den Kästchen feine helle Linien.
        var scale = TopLevel.GetTopLevel(this)?.RenderScaling ?? 1;
        var box = Math.Floor(Math.Min(Bounds.Width, Bounds.Height) * scale / rows.Count) / scale;
        var start = Math.Round((Bounds.Width - box * rows.Count) / 2 * scale) / scale;
        using var _ = g.PushRenderOptions(new() { EdgeMode = EdgeMode.Aliased });
        for (var y = 0; y < rows.Count; y++)
            for (int x = 0, end; x < rows.Count; x = end + 1)
            {
                for (end = x; end < rows.Count && rows[y][end]; end++) { }
                if (end > x) g.FillRectangle(Brushes.Black, new(start + x * box, start + y * box, (end - x) * box, box));
            }
    }
}
