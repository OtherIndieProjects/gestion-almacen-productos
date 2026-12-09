using GestionAlmacenProductos.Mobile.Services;
using GestionAlmacenProductos.Shared.Catalog;

namespace GestionAlmacenProductos.Mobile.Pages;

/// <summary>Importa catalog.json exportado desde el PC. Solo Admin o Gerente.</summary>
public sealed class CatalogImportPage : ContentPage
{
    private readonly AppCatalogStore _catalog;
    private readonly ApiClient _api;
    private readonly Editor _json = new()
    {
        Placeholder = "{ \"warehouseIds\": [...], \"materialIds\": [...] }",
        AutoSize = EditorAutoSizeOption.TextChanges,
        HeightRequest = 220,
        FontFamily = "monospace",
    };
    private readonly Label _status = new() { FontSize = 13, TextColor = Color.FromArgb("#5C6B73") };
    private readonly Button _importBtn = new() { Text = "Importar JSON", BackgroundColor = Color.FromArgb("#0F766E") };
    private readonly Button _pickBtn = new() { Text = "Abrir archivo…", BackgroundColor = Color.FromArgb("#64748B") };
    private bool _busy;

    public CatalogImportPage(AppCatalogStore catalog, ApiClient api)
    {
        _catalog = catalog;
        _api = api;
        Title = "Catálogo";
        _importBtn.Clicked += async (_, _) => await ImportPastedAsync();
        _pickBtn.Clicked += async (_, _) => await ImportFileAsync();

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 16,
                Spacing = 12,
                Children =
                {
                    new Label
                    {
                        Text = "Pega el JSON exportado desde el PC (Catálogo → Exportar) o abre el archivo catalog.json.",
                        LineBreakMode = LineBreakMode.WordWrap,
                    },
                    _json,
                    _pickBtn,
                    _importBtn,
                    _status,
                }
            }
        };

        Appearing += (_, _) =>
        {
            if (!_api.IsAdminOrGerente)
            {
                _importBtn.IsEnabled = false;
                _pickBtn.IsEnabled = false;
                _json.IsEnabled = false;
                _status.Text = "Solo Admin o Gerente puede importar el catálogo.";
                return;
            }

            var snap = _catalog.Snapshot();
            _status.Text = _catalog.IsEmpty
                ? "Catálogo vacío: el operario no verá almacenes hasta importar."
                : $"Actual: {snap.WarehouseIds.Count} almacenes, {snap.MaterialIds.Count} materiales.";
        };
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _importBtn.IsEnabled = !busy;
        _pickBtn.IsEnabled = !busy;
        _json.IsEnabled = !busy;
    }

    private Task<bool> ConfirmOverwriteAsync() =>
        DisplayAlert("Catálogo", "¿Sustituir el catálogo actual?", "Sí", "No");

    private async Task ImportPastedAsync()
    {
        if (_busy || !_api.IsAdminOrGerente) return;
        SetBusy(true);
        try
        {
            if (!await ConfirmOverwriteAsync()) return;
            var snap = _catalog.ImportJson(_json.Text ?? "");
            _status.Text = $"Importado: {snap.WarehouseIds.Count} almacenes, {snap.MaterialIds.Count} materiales.";
            await DisplayAlert("Catálogo", "Importación correcta.", "OK");
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            await DisplayAlert("Catálogo", ex.Message, "OK");
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ImportFileAsync()
    {
        if (_busy || !_api.IsAdminOrGerente) return;
        SetBusy(true);
        try
        {
            var result = await FilePicker.Default.PickAsync(new PickOptions
            {
                PickerTitle = "catalog.json",
                FileTypes = new FilePickerFileType(new Dictionary<DevicePlatform, IEnumerable<string>>
                {
                    { DevicePlatform.Android, new[] { "application/json", "text/plain", "*/*" } },
                    { DevicePlatform.WinUI, new[] { ".json" } },
                }),
            });
            if (result is null) return;
            await using var stream = await result.OpenReadAsync();
            using var reader = new StreamReader(stream);
            var json = await reader.ReadToEndAsync();
            _json.Text = json;
            if (!await ConfirmOverwriteAsync()) return;
            var snap = _catalog.ImportJson(json);
            _status.Text = $"Importado: {snap.WarehouseIds.Count} almacenes, {snap.MaterialIds.Count} materiales.";
            await DisplayAlert("Catálogo", "Importación correcta.", "OK");
        }
        catch (Exception ex)
        {
            _status.Text = ex.Message;
            await DisplayAlert("Catálogo", ex.Message, "OK");
        }
        finally
        {
            SetBusy(false);
        }
    }
}
