using System.Text;
using System.Windows;
using System.Windows.Controls;
using GestionAlmacenProductos.Shared.Catalog;
using GestionAlmacenProductos.Shared.Logi;

namespace GestionAlmacenProductos.PC;

/// <summary>Herramientas de inventario Logi: below-min, lots, barcodes, counts, reconcile.</summary>
internal sealed class InventoryToolsDialog : Window
{
    private readonly LogiClient _client;
    private readonly AppCatalogStore _catalog;
    private readonly TextBox _output = new()
    {
        IsReadOnly = true,
        TextWrapping = TextWrapping.Wrap,
        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
        AcceptsReturn = true,
        FontFamily = new System.Windows.Media.FontFamily("Consolas"),
        FontSize = 12,
    };
    private readonly ComboBox _materialCombo = new() { DisplayMemberPath = "DisplayName", MinWidth = 260 };
    private readonly ComboBox _warehouseCombo = new() { DisplayMemberPath = "Name", MinWidth = 220 };
    private readonly ComboBox _barcodeCombo = new() { DisplayMemberPath = "Label", MinWidth = 220 };
    private readonly TextBox _countQtyBox = new() { Width = 80, Text = "0" };
    private readonly TextBox _countRowBox = new() { Width = 48 };
    private readonly TextBox _countPosBox = new() { Width = 48 };
    private readonly TextBox _countLotBox = new() { Width = 90 };
    private readonly WarehousePlacementMapper _mapper;
    private readonly List<(Button Button, Func<bool>? Allow)> _actionButtons = [];
    private List<LogiMaterialRow> _materials = [];
    private List<LogiWarehouseRow> _warehouses = [];
    private List<LogiMaterialBarcodeRow> _barcodes = [];
    private bool _busy;

    private InventoryToolsDialog(LogiClient client, AppCatalogStore catalog, WarehousePlacementMapper mapper)
    {
        _client = client;
        _catalog = catalog;
        _mapper = mapper;
        Title = "Inventario · Logi Compass";
        Width = 720;
        Height = 560;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;

        var root = new DockPanel { Margin = new Thickness(12) };
        Content = root;

        var toolbar = new WrapPanel { Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(toolbar, Dock.Top);

        void AddBtn(string text, RoutedEventHandler handler, Func<bool>? allow = null)
        {
            var b = new Button
            {
                Content = text,
                Margin = new Thickness(0, 0, 8, 8),
                Padding = new Thickness(10, 4, 10, 4),
                IsEnabled = allow?.Invoke() ?? true,
            };
            b.Click += handler;
            _actionButtons.Add((b, allow));
            toolbar.Children.Add(b);
        }

        AddBtn("Bajo mínimo", async (_, _) => await RunAsync(LoadBelowMinAsync));
        AddBtn("Reconciliar", async (_, _) => await RunAsync(ReconcileAsync), () => _client.CanAdjustStock);
        AddBtn("Lotes material", async (_, _) => await RunAsync(LoadLotsAsync));
        AddBtn("Códigos material", async (_, _) => await RunAsync(LoadBarcodesAsync));
        AddBtn("Borrar código", async (_, _) => await RunAsync(DeleteBarcodeAsync), () => _client.CanManageMaterial);
        AddBtn("Conteo + post", async (_, _) => await RunAsync(CountAndPostAsync), () => _client.CanCountStock);

        var selectors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 8) };
        DockPanel.SetDock(selectors, Dock.Top);
        selectors.Children.Add(new TextBlock { Text = "Material", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 0, 6, 0) });
        selectors.Children.Add(_materialCombo);
        selectors.Children.Add(new TextBlock { Text = "Almacén", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        selectors.Children.Add(_warehouseCombo);
        selectors.Children.Add(new TextBlock { Text = "Fila", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        selectors.Children.Add(_countRowBox);
        selectors.Children.Add(new TextBlock { Text = "Puesto", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        selectors.Children.Add(_countPosBox);
        selectors.Children.Add(new TextBlock { Text = "Lote", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        selectors.Children.Add(_countLotBox);
        selectors.Children.Add(new TextBlock { Text = "Contado", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        selectors.Children.Add(_countQtyBox);
        selectors.Children.Add(new TextBlock { Text = "Codigo", VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(12, 0, 6, 0) });
        selectors.Children.Add(_barcodeCombo);

        root.Children.Add(toolbar);
        root.Children.Add(selectors);
        root.Children.Add(_output);

        _materialCombo.SelectionChanged += async (_, _) => await RefreshBarcodeComboAsync();
        Loaded += async (_, _) => await RunAsync(LoadSelectorsAsync);
    }

    public static void Show(Window owner, LogiClient client, AppCatalogStore catalog, WarehousePlacementMapper mapper)
    {
        var dlg = new InventoryToolsDialog(client, catalog, mapper) { Owner = owner };
        dlg.ShowDialog();
    }

    private async Task LoadSelectorsAsync()
    {
        try
        {
            _materials = _catalog.FilterMaterials(
                    await _client.ListMaterialsAsync(),
                    m => m.Id,
                    _client.IsAdminOrGerente)
                .Where(m => m.IsActive)
                .OrderBy(m => m.Code)
                .ToList();
            _warehouses = _catalog.FilterWarehouses(
                    (await _client.ListWarehousesAsync("Almacen")).Where(WarehousePlacementMapper.IsOperationalAlmacen),
                    w => w.Id,
                    _client.IsAdminOrGerente)
                .OrderBy(w => w.Code)
                .ToList();
            _materialCombo.ItemsSource = _materials.Select(m => new
            {
                m.Id,
                DisplayName = string.IsNullOrWhiteSpace(m.DisplayName) ? m.Code : $"{m.Code} — {m.DisplayName}",
                Row = m,
            }).ToList();
            _warehouseCombo.ItemsSource = _warehouses.Select(w => new
            {
                w.Id,
                Name = $"{w.Code} — {w.Name}",
                Row = w,
            }).ToList();
            if (_materials.Count > 0) _materialCombo.SelectedIndex = 0;
            if (_warehouses.Count > 0) _warehouseCombo.SelectedIndex = 0;
            await RefreshBarcodeComboAsync();
        }
        catch (Exception ex)
        {
            _output.Text = ex.Message;
        }
    }

    private async Task RefreshBarcodeComboAsync()
    {
        var mat = SelectedMaterial();
        if (mat is null)
        {
            _barcodes = [];
            _barcodeCombo.ItemsSource = null;
            return;
        }

        try
        {
            _barcodes = await _client.ListMaterialBarcodesAsync(mat.Id);
            _barcodeCombo.ItemsSource = _barcodes.Select(c => new
            {
                c.Id,
                Label = $"{c.Scheme} {c.Value} (pack {c.PackQuantity})",
                Row = c,
            }).ToList();
            _barcodeCombo.SelectedIndex = _barcodes.Count > 0 ? 0 : -1;
        }
        catch (Exception ex)
        {
            _output.Text = ex.Message;
        }
    }

    private LogiMaterialRow? SelectedMaterial()
    {
        if (_materialCombo.SelectedItem is null) return null;
        var idProp = _materialCombo.SelectedItem.GetType().GetProperty("Row");
        return idProp?.GetValue(_materialCombo.SelectedItem) as LogiMaterialRow;
    }

    private LogiWarehouseRow? SelectedWarehouse()
    {
        if (_warehouseCombo.SelectedItem is null) return null;
        var idProp = _warehouseCombo.SelectedItem.GetType().GetProperty("Row");
        return idProp?.GetValue(_warehouseCombo.SelectedItem) as LogiWarehouseRow;
    }

    private void SetActionsEnabled(bool enabled)
    {
        foreach (var (button, allow) in _actionButtons)
            button.IsEnabled = enabled && (allow?.Invoke() ?? true);
        _materialCombo.IsEnabled = enabled;
        _warehouseCombo.IsEnabled = enabled;
        _barcodeCombo.IsEnabled = enabled;
        _countQtyBox.IsEnabled = enabled;
        _countRowBox.IsEnabled = enabled;
        _countPosBox.IsEnabled = enabled;
        _countLotBox.IsEnabled = enabled;
    }

    private bool Confirm(string message) =>
        MessageBox.Show(this, message, Title, MessageBoxButton.YesNo, MessageBoxImage.Warning) == MessageBoxResult.Yes;

    private async Task RunAsync(Func<Task> action)
    {
        if (_busy) return;
        _busy = true;
        SetActionsEnabled(false);
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _output.Text = ex.Message;
        }
        finally
        {
            _busy = false;
            SetActionsEnabled(true);
        }
    }

    private async Task LoadBelowMinAsync()
    {
        if (!_client.CanReadStock)
            throw new InvalidOperationException("Sin permiso Stock.Read.");
        var rows = await _client.ListBelowMinimumAsync();
        var sb = new StringBuilder();
        sb.AppendLine($"Bajo mínimo: {rows.Count} líneas");
        foreach (var r in rows.Take(200))
            sb.AppendLine($"{r.WarehouseCode} · {r.MaterialCode} qty={r.Quantity} min={r.MinQuantity} loc={r.LocationCode}");
        _output.Text = sb.ToString();
    }

    private async Task ReconcileAsync()
    {
        if (!_client.CanAdjustStock)
            throw new InvalidOperationException("Sin permiso Stock.Adjust.");
        if (!Confirm("Reconciliar el stock con el libro mayor?"))
            return;
        var result = await _client.ReconcileStockAsync();
        var sb = new StringBuilder();
        sb.AppendLine(result.IsConsistent ? "Reconciliación OK: stock coherente." : "Hay diferencias:");
        foreach (var d in result.Differences)
            sb.AppendLine($"mat={d.MaterialId} wh={d.WarehouseId} bal={d.BalanceQuantity} led={d.LedgerQuantity} diff={d.Difference}");
        _output.Text = sb.ToString();
    }

    private async Task LoadLotsAsync()
    {
        var mat = SelectedMaterial() ?? throw new InvalidOperationException("Selecciona material.");
        if (!_client.CanReadStock)
            throw new InvalidOperationException("Sin permiso Stock.Read.");
        var lots = await _client.ListLotsAsync(mat.Id);
        var sb = new StringBuilder();
        sb.AppendLine($"Lotes de {mat.Code} (requiresLot={mat.RequiresLot}): {lots.Count}");
        sb.AppendLine("Nota: alta de lotes se hace en Logi (p.ej. recepción); aquí solo listado.");
        foreach (var lot in lots)
            sb.AppendLine($"{lot.Code} · cad={lot.ExpiryDate?.ToString("yyyy-MM-dd") ?? "—"} · {lot.Id}");
        _output.Text = sb.ToString();
    }

    private async Task LoadBarcodesAsync()
    {
        var mat = SelectedMaterial() ?? throw new InvalidOperationException("Selecciona material.");
        var codes = await _client.ListMaterialBarcodesAsync(mat.Id);
        var sb = new StringBuilder();
        sb.AppendLine($"Códigos de {mat.Code}: {codes.Count}");
        foreach (var c in codes)
            sb.AppendLine($"{c.Scheme} {c.Value} pack={c.PackQuantity} id={c.Id}");
        _output.Text = sb.ToString();
    }

    private async Task DeleteBarcodeAsync()
    {
        if (!_client.CanManageMaterial)
            throw new InvalidOperationException("Sin permiso Material.Manage.");
        var mat = SelectedMaterial() ?? throw new InvalidOperationException("Selecciona material.");
        await RefreshBarcodeComboAsync();
        if (_barcodes.Count == 0)
        {
            _output.Text = "Sin codigos que borrar.";
            return;
        }

        var pick = SelectedBarcode() ?? throw new InvalidOperationException("Selecciona un codigo en la lista.");
        if (!Confirm($"Borrar codigo {pick.Value} ({pick.Scheme}) del material {mat.Code}?"))
            return;
        await _client.DeleteBarcodeAsync(mat.Id, pick.Id);
        await RefreshBarcodeComboAsync();
        _output.Text = $"Borrado {pick.Value}. Quedan {_barcodes.Count} codigos.";
    }

    private LogiMaterialBarcodeRow? SelectedBarcode()
    {
        if (_barcodeCombo.SelectedItem is null) return null;
        var prop = _barcodeCombo.SelectedItem.GetType().GetProperty("Row");
        return prop?.GetValue(_barcodeCombo.SelectedItem) as LogiMaterialBarcodeRow;
    }

    private async Task CountAndPostAsync()
    {
        if (!_client.CanCountStock)
            throw new InvalidOperationException("Sin permiso Stock.Count.");
        var mat = SelectedMaterial() ?? throw new InvalidOperationException("Selecciona material.");
        var wh = SelectedWarehouse() ?? throw new InvalidOperationException("Selecciona almacén.");
        if (!decimal.TryParse(_countQtyBox.Text, out var qty) || qty < 0)
            throw new InvalidOperationException("Cantidad contada inválida.");

        var rowText = (_countRowBox.Text ?? "").Trim();
        var posText = (_countPosBox.Text ?? "").Trim();
        if (rowText.Length > 0 || posText.Length > 0)
        {
            if (!int.TryParse(rowText, out var row) || !int.TryParse(posText, out var pos) || row < 1 || pos < 1)
                throw new InvalidOperationException("Indica fila y puesto de la plaza.");
            if (qty != decimal.Truncate(qty) || qty > int.MaxValue)
                throw new InvalidOperationException("Cantidad contada inválida.");
            var lot = (_countLotBox.Text ?? "").Trim();
            if (!Confirm($"Dejar {(int)qty} de {mat.Code} en fila {row} puesto {pos}? El ajuste mueve stock contra la raíz y no usa Opening."))
                return;
            var result = await _mapper.CycleCountSlotAsync(
                wh.Id, mat.Id, row, pos, (int)qty, lot.Length == 0 ? null : lot);
            _output.Text = $"Plaza F{row} P{pos}: había {result.Before} → contado {result.Counted}. Sin Opening.";
            return;
        }

        if (!Confirm($"Crear y postear el conteo de {mat.Code} en {wh.Code} ({qty})?"))
            return;

        // El post de Logi solo ajusta root sin lote; rechazar si hay stock en plazas/lotes.
        var locs = await _client.ListLocationsAsync(wh.Id);
        var root = WarehousePlacementMapper.FindRoot(locs);
        if (root is null)
            throw new InvalidOperationException("No hay ubicación raíz (Root o DEFAULT). El conteo no puede continuar.");
        var stock = (await _client.ListStockAsync())
            .Where(s => s.MaterialId == mat.Id && s.WarehouseId == wh.Id && s.Quantity > 0)
            .ToList();
        if (stock.Any(s => s.LocationId != root.Id || s.LotId != Guid.Empty))
        {
            throw new InvalidOperationException(
                "Conteo solo admite stock en la raíz del almacén sin lote. Mueva o ajuste plazas/lotes en Logi primero.");
        }

        var idempotencyKey = Guid.NewGuid().ToString("N");
        var created = await _client.CreateInventoryCountAsync(
            wh.Id,
            [(mat.Id, qty)]);
        await _client.PostInventoryCountAsync(created.Id, idempotencyKey);
        var sb = new StringBuilder();
        sb.AppendLine($"Conteo {created.Number} ({created.Id}) creado y posteado. Status={created.Status}");
        foreach (var line in created.Lines)
            sb.AppendLine($"mat={line.MaterialId} sys={line.SystemQuantity} counted={line.CountedQuantity} diff={line.Difference}");
        _output.Text = sb.ToString();
    }
}
