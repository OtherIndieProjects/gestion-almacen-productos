namespace GestionAlmacenProductos.PC.Labels;

internal sealed record LabelMediaPreset(
    string Id,
    string DisplayName,
    double WidthMm,
    double HeightMm,
    bool IsSheet,
    int Columns,
    int Rows)
{
    public static IReadOnlyList<LabelMediaPreset> All { get; } =
    [
        new("50x30", "Pegatina 50×30 mm", 50, 30, false, 1, 1),
        new("58x40", "Térmica 58×40 mm", 58, 40, false, 1, 1),
        new("70x40", "Trade item 70×40 mm", 70, 40, false, 1, 1),
        new("100x70", "Caja 100×70 mm", 100, 70, false, 1, 1),
        new("100x150", "Caja / expedición 100×150 mm", 100, 150, false, 1, 1),
        new("4x6", "4×6 in (≈102×152 mm)", 101.6, 152.4, false, 1, 1),
        new("a6", "GS1 A6 105×148 mm", 105, 148, false, 1, 1),
        new("a5", "GS1 A5 148×210 mm", 148, 210, false, 1, 1),
        new("a4-2x7", "DIN A4 · 2×7 etiquetas (70×36)", 210, 297, true, 2, 7),
        new("a4-3x8", "DIN A4 · 3×8 etiquetas (63×34)", 210, 297, true, 3, 8),
        new("custom", "Personalizado", 70, 40, false, 1, 1),
    ];
}

internal sealed record GlobalLabelStyleOption(string Id, string DisplayName)
{
    public static IReadOnlyList<GlobalLabelStyleOption> All { get; } =
    [
        new("passport", "Pasaporte material (todo lo rellenado)"),
        new("tradeItem", "Trade item / unidad de venta"),
        new("casePack", "Caja / outer (ITF-14)"),
        new("logisticsUnit", "Unidad logística GS1 (SSCC)"),
    ];
}

internal sealed record GlobalLabelOrientationOption(string Id, string DisplayName)
{
    public static IReadOnlyList<GlobalLabelOrientationOption> All { get; } =
    [
        new("portrait", "Vertical (portrait)"),
        new("landscape", "Horizontal (landscape)"),
    ];
}

internal static class LabelSymbology
{
    public static string AutoFormat(string code)
    {
        var digits = new string((code ?? "").Where(char.IsDigit).ToArray());
        if (digits.Length == 13) return "ean13";
        if (digits.Length == 14) return "itf14";
        if (digits.Length == 12) return "upca";
        if (digits.Length == 8) return "ean8";
        if ((code ?? "").Contains("http", StringComparison.OrdinalIgnoreCase)
            || (code ?? "").Contains("/01/", StringComparison.Ordinal))
            return "qr";
        if ((code ?? "").Contains('(') || (code ?? "").Contains('\u001d'))
            return "code128";
        return "code128";
    }

    public static IReadOnlyList<string> Formats { get; } =
        ["auto", "ean13", "itf14", "ean8", "upca", "code128", "qr", "datamatrix"];
}
