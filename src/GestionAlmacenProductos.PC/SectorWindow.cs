using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using GestionAlmacenProductos.Shared.Logi;

namespace GestionAlmacenProductos.PC;

public sealed class SectorWindow : Window
{
    private readonly LogiClient _client;
    private readonly string _profile;
    private readonly TextBox _material = new();
    private readonly TextBox _temp = new() { Text = "chilled" };
    private readonly TextBox _min = new() { Text = "2" };
    private readonly TextBox _max = new() { Text = "8" };
    private readonly TextBox _minutes = new() { Text = "30" };
    private readonly TextBox _allergens = new();
    private readonly TextBox _un = new();
    private readonly TextBox _storage = new();
    private readonly TextBox _shipping = new();
    private readonly CheckBox _catch = new() { Content = "Peso variable" };
    private readonly TextBox _device = new();
    private readonly TextBox _location = new();
    private readonly TextBox _sensor = new();
    private readonly TextBox _celsius = new();
    private readonly TextBox _serial = new();
    private readonly TextBox _log = new() { IsReadOnly = true, AcceptsReturn = true, Height = 160, TextWrapping = TextWrapping.Wrap };

    public SectorWindow(LogiClient client, string profile)
    {
        _client = client;
        _profile = profile;
        Title = "Ficha y frío";
        Width = 560;
        Height = 720;
        var panel = new StackPanel { Margin = new Thickness(16) };
        panel.Children.Add(Label("Código de material"));
        panel.Children.Add(_material);
        if (ProductProfile.ShowsCold(profile))
        {
            panel.Children.Add(Label("Clase (ambient, chilled, frozen, controlled)"));
            panel.Children.Add(_temp);
            panel.Children.Add(Label("Mínimo °C / máximo °C / minutos fuera"));
            panel.Children.Add(_min);
            panel.Children.Add(_max);
            panel.Children.Add(_minutes);
            panel.Children.Add(Label("Dispositivo, ubicación y sonda"));
            panel.Children.Add(_device);
            panel.Children.Add(_location);
            panel.Children.Add(_sensor);
            panel.Children.Add(_celsius);
        }

        if (ProductProfile.ShowsFood(profile))
        {
            panel.Children.Add(Label("Alérgenos UE, separados por coma"));
            panel.Children.Add(_allergens);
            panel.Children.Add(_catch);
        }

        if (ProductProfile.ShowsChemical(profile))
        {
            panel.Children.Add(Label("ONU, nombre de expedición y clase LGK"));
            panel.Children.Add(_un);
            panel.Children.Add(_shipping);
            panel.Children.Add(_storage);
        }

        if (ProductProfile.ShowsSerial(profile))
        {
            panel.Children.Add(Label("Número de serie"));
            panel.Children.Add(_serial);
        }

        var save = new Button { Content = "Guardar ficha", Margin = new Thickness(0, 12, 8, 0) };
        var bind = new Button { Content = "Atar sonda", Margin = new Thickness(0, 8, 8, 0) };
        var read = new Button { Content = "Registrar lectura", Margin = new Thickness(0, 8, 8, 0) };
        var list = new Button { Content = "Ver excursiones abiertas", Margin = new Thickness(0, 8, 0, 8) };
        save.Click += async (_, _) => await SaveAsync();
        bind.Click += async (_, _) => await BindAsync();
        read.Click += async (_, _) => await ReadAsync();
        list.Click += async (_, _) => await ListAsync();
        panel.Children.Add(save);
        if (ProductProfile.ShowsCold(profile))
        {
            panel.Children.Add(bind);
            panel.Children.Add(read);
            panel.Children.Add(list);
        }

        panel.Children.Add(_log);
        Content = new ScrollViewer { Content = panel };
    }

    private async Task SaveAsync()
    {
        try
        {
            var material = await FindMaterialAsync();
            await _client.SaveHandlingAsync(material, new
            {
                tempClass = Empty(_temp.Text),
                minCelsius = Decimal(_min.Text),
                maxCelsius = Decimal(_max.Text),
                maxMinutesOut = Int(_minutes.Text),
                allergens = Empty(_allergens.Text),
                catchWeight = _catch.IsChecked == true,
                requiresSerial = ProductProfile.ShowsSerial(_profile) && _serial.Text.Trim().Length > 0,
                unNumber = Empty(_un.Text),
                shippingName = Empty(_shipping.Text),
                storageClass = Empty(_storage.Text),
            });
            if (ProductProfile.ShowsSerial(_profile) && _serial.Text.Trim().Length > 0)
            {
                await _client.SetSerialAsync(material, _serial.Text.Trim(), "stored");
            }

            _log.Text = "Ficha guardada.";
        }
        catch (Exception ex)
        {
            _log.Text = ex.Message;
        }
    }

    private async Task BindAsync()
    {
        try
        {
            if (!Guid.TryParse(_device.Text.Trim(), out var device) || !Guid.TryParse(_location.Text.Trim(), out var location))
            {
                _log.Text = "Indica el dispositivo y la ubicación.";
                return;
            }

            var id = await _client.BindSensorAsync(device, location);
            _sensor.Text = id.ToString("D");
            _log.Text = "Sonda atada.";
        }
        catch (Exception ex)
        {
            _log.Text = ex.Message;
        }
    }

    private async Task ReadAsync()
    {
        try
        {
            if (!Guid.TryParse(_sensor.Text.Trim(), out var sensor) || !decimal.TryParse(_celsius.Text.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var celsius))
            {
                _log.Text = "Indica el id de la sonda y los grados.";
                return;
            }

            await _client.AddReadingAsync(sensor, celsius, null);
            _log.Text = "Lectura registrada.";
        }
        catch (Exception ex)
        {
            _log.Text = ex.Message;
        }
    }

    private async Task ListAsync()
    {
        try
        {
            var rows = await _client.ListOpenExcursionsAsync();
            _log.Text = rows.Count == 0
                ? "No hay excursiones abiertas."
                : string.Join(Environment.NewLine, rows.Select(row => $"{row.Started}  {row.Min}–{row.Max}  {row.Status}"));
        }
        catch (Exception ex)
        {
            _log.Text = ex.Message;
        }
    }

    private async Task<Guid> FindMaterialAsync()
    {
        var code = _material.Text.Trim();
        var rows = await _client.ListMaterialsAsync();
        var hit = rows.FirstOrDefault(row => string.Equals(row.Code, code, StringComparison.OrdinalIgnoreCase));
        if (hit is null || hit.Id == Guid.Empty)
        {
            throw new InvalidOperationException("No está ese material.");
        }

        return hit.Id;
    }

    private static TextBlock Label(string text) => new() { Text = text, Margin = new Thickness(0, 10, 0, 4) };

    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static decimal? Decimal(string value) =>
        decimal.TryParse(value.Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var number) ? number : null;

    private static int? Int(string value) =>
        int.TryParse(value.Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out var number) ? number : null;
}
