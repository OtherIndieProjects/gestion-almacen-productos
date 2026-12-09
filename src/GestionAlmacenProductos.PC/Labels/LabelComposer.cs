using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GestionAlmacenProductos.PC.Labels;

internal sealed class LabelContent
{
    public string Title { get; set; } = "";
    public string Code { get; set; } = "";
    public string? SecondaryCode { get; set; }
    public string? Lot { get; set; }
    public string? Expiry { get; set; }
    public string? Commodity { get; set; }
    public string? Origin { get; set; }
    public string Format { get; set; } = "ean13";
    public byte[]? SymbolPng { get; set; }
}

internal static class LabelComposer
{
    private const double DipPerMm = 96.0 / 25.4;

    public static Size MmToDip(double widthMm, double heightMm) =>
        new(widthMm * DipPerMm, heightMm * DipPerMm);

    public static (int WidthPx, int HeightPx) SymbolPixelsForMedia(double widthMm, double heightMm, int dpi = 203)
    {
        var w = Math.Clamp((int)Math.Round(widthMm / 25.4 * dpi * 0.85), 120, 2400);
        var h = Math.Clamp((int)Math.Round(heightMm / 25.4 * dpi * 0.35), 60, 1200);
        return (w, h);
    }

    public static DrawingVisual ComposeCell(LabelContent content, double widthMm, double heightMm)
    {
        var size = MmToDip(widthMm, heightMm);
        var visual = new DrawingVisual();
        using var dc = visual.RenderOpen();
        dc.DrawRectangle(Brushes.White, new Pen(Brushes.LightGray, 0.5), new Rect(0, 0, size.Width, size.Height));

        var pad = Math.Max(4, size.Width * 0.04);
        var y = pad;
        var title = Trunc(content.Title, 48);
        if (!string.IsNullOrWhiteSpace(title))
        {
            var ft = Text(title, Math.Max(9, size.Height * 0.08), FontWeights.SemiBold);
            dc.DrawText(ft, new Point(pad, y));
            y += ft.Height + 2;
        }

        if (content.SymbolPng is { Length: > 0 })
        {
            var bmp = LoadPng(content.SymbolPng);
            var maxH = size.Height * 0.42;
            var maxW = size.Width - pad * 2;
            var scale = Math.Min(maxW / bmp.PixelWidth, maxH / bmp.PixelHeight);
            var bw = bmp.PixelWidth * scale;
            var bh = bmp.PixelHeight * scale;
            var x = (size.Width - bw) / 2;
            dc.DrawImage(bmp, new Rect(x, y, bw, bh));
            y += bh + 3;
        }

        var hri = Trunc(content.Code, 40);
        if (!string.IsNullOrWhiteSpace(hri))
        {
            var ft = Text(hri, Math.Max(8, size.Height * 0.06), FontWeights.Normal);
            dc.DrawText(ft, new Point((size.Width - ft.Width) / 2, y));
            y += ft.Height + 2;
        }

        var lines = new List<string>();
        if (!string.IsNullOrWhiteSpace(content.SecondaryCode))
            lines.Add("Alt: " + Trunc(content.SecondaryCode, 28));
        if (!string.IsNullOrWhiteSpace(content.Lot))
            lines.Add("Lote: " + Trunc(content.Lot, 24));
        if (!string.IsNullOrWhiteSpace(content.Expiry))
            lines.Add("Cad: " + content.Expiry);
        if (!string.IsNullOrWhiteSpace(content.Commodity))
            lines.Add("HS: " + content.Commodity);
        if (!string.IsNullOrWhiteSpace(content.Origin))
            lines.Add("Origen: " + content.Origin);
        lines.Add(content.Format.ToUpperInvariant());

        foreach (var line in lines)
        {
            if (y > size.Height - pad) break;
            var ft = Text(line, Math.Max(7, size.Height * 0.05), FontWeights.Normal);
            dc.DrawText(ft, new Point(pad, y));
            y += ft.Height + 1;
        }

        return visual;
    }

    public static BitmapSource RenderPreview(LabelContent content, double widthMm, double heightMm, double scale = 2)
    {
        var visual = ComposeCell(content, widthMm, heightMm);
        var size = MmToDip(widthMm, heightMm);
        var rtb = new RenderTargetBitmap(
            Math.Max(1, (int)(size.Width * scale)),
            Math.Max(1, (int)(size.Height * scale)),
            96 * scale,
            96 * scale,
            PixelFormats.Pbgra32);
        rtb.Render(visual);
        rtb.Freeze();
        return rtb;
    }

    private static FormattedText Text(string text, double fontSize, FontWeight weight) =>
        new(
            text,
            CultureInfo.CurrentUICulture,
            FlowDirection.LeftToRight,
            new Typeface(new FontFamily("Segoe UI"), FontStyles.Normal, weight, FontStretches.Normal),
            fontSize,
            Brushes.Black,
            1.25);

    private static BitmapSource LoadPng(byte[] png)
    {
        var bmp = new BitmapImage();
        using var ms = new MemoryStream(png);
        bmp.BeginInit();
        bmp.CacheOption = BitmapCacheOption.OnLoad;
        bmp.StreamSource = ms;
        bmp.EndInit();
        bmp.Freeze();
        return bmp;
    }

    private static string Trunc(string? value, int max)
    {
        var t = (value ?? "").Trim();
        return t.Length <= max ? t : t[..max] + "…";
    }
}
