using ZXing.Net.Maui;
using ZXing.Net.Maui.Controls;

namespace GestionAlmacenProductos.Mobile.Pages;

/// <summary>Escaneo de cámara (EAN/DUN/GS1) vía ZXing.</summary>
public sealed class BarcodeScanPage : ContentPage
{
    private readonly TaskCompletionSource<string?> _tcs = new();
    private bool _done;

    public BarcodeScanPage()
    {
        Title = "Escanear";
        var reader = new CameraBarcodeReaderView
        {
            Options = new BarcodeReaderOptions
            {
                Formats = BarcodeFormat.Ean13 | BarcodeFormat.Ean8 | BarcodeFormat.UpcA
                    | BarcodeFormat.Code128 | BarcodeFormat.Itf
                    | BarcodeFormat.QrCode | BarcodeFormat.DataMatrix,
                AutoRotate = true,
                Multiple = false,
            },
            HeightRequest = 360,
        };
        reader.BarcodesDetected += OnDetected;

        var cancel = new Button { Text = "Cancelar", BackgroundColor = Color.FromArgb("#64748B") };
        cancel.Clicked += async (_, _) =>
        {
            if (_done) return;
            _done = true;
            _tcs.TrySetResult(null);
            await Navigation.PopAsync();
        };

        Content = new VerticalStackLayout
        {
            Padding = 12,
            Spacing = 12,
            Children =
            {
                new Label { Text = "Apunta al código de barras o QR." },
                reader,
                cancel,
            }
        };
    }

    public Task<string?> WaitResultAsync() => _tcs.Task;

    private async void OnDetected(object? sender, BarcodeDetectionEventArgs e)
    {
        if (_done) return;
        var value = e.Results?.FirstOrDefault()?.Value;
        if (string.IsNullOrWhiteSpace(value)) return;
        _done = true;
        _tcs.TrySetResult(value.Trim());
        await MainThread.InvokeOnMainThreadAsync(async () =>
        {
            if (Navigation.NavigationStack.Contains(this))
                await Navigation.PopAsync();
        });
    }
}
