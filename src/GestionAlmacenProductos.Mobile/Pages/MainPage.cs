using System.Globalization;
using GestionAlmacenProductos.Mobile.Services;
using GestionAlmacenProductos.Shared.Dtos;
using GestionAlmacenProductos.Shared.Logi;

namespace GestionAlmacenProductos.Mobile.Pages;

public class MainPage : ContentPage
{
    private readonly AppSettings _settings;
    private readonly LocService _loc;
    private readonly ApiClient _api;
    private readonly BrandService _brand;
    private readonly IServiceProvider _services;
    private readonly Image _logo = new() { HeightRequest = 48, Aspect = Aspect.AspectFit, IsVisible = false };
    private readonly Picker _warehousePicker = new();
    private readonly Label _limits = new() { TextColor = Color.FromArgb("#5C6B73"), FontSize = 13 };
    private readonly Label _block = new() { TextColor = Color.FromArgb("#B45309"), FontAttributes = FontAttributes.Bold };
    private readonly Label _whLabel = new();
    private readonly Label _modelLabel = new();
    private readonly Label _binLabel = new();
    private readonly Label _colorLabel = new();
    private readonly Label _rowLabel = new();
    private readonly Label _posLabel = new();
    private readonly Label _gpsLabel = new() { VerticalOptions = LayoutOptions.Center };
    private readonly Label _onlineHint = new() { TextColor = Color.FromArgb("#5C6B73"), FontSize = 12 };
    private readonly Label _titleLabel = new() { FontSize = 28, FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#0F766E") };
    private readonly Label _tagLabel = new() { TextColor = Color.FromArgb("#5C6B73") };
    private readonly Entry _model = new() { Keyboard = Keyboard.Text, Placeholder = "Joy07", ReturnType = ReturnType.Next };
    private readonly Entry _bin = new() { Keyboard = Keyboard.Text, ReturnType = ReturnType.Next };
    private readonly Entry _color = new() { Keyboard = Keyboard.Text, ReturnType = ReturnType.Next };
    private readonly Label _lotLabel = new();
    private readonly Entry _lot = new() { Keyboard = Keyboard.Text, ReturnType = ReturnType.Next };
    private readonly Button _createLotBtn = new() { Text = "Alta lote", IsVisible = false, BackgroundColor = Color.FromArgb("#0369A1") };
    private readonly Entry _qty = new() { Keyboard = Keyboard.Numeric, Text = "1", ReturnType = ReturnType.Next };
    private readonly Entry _row = new() { Keyboard = Keyboard.Numeric, ReturnType = ReturnType.Next };
    private readonly Entry _pos = new() { Keyboard = Keyboard.Numeric, ReturnType = ReturnType.Go };
    private readonly Label _moveRowLabel = new();
    private readonly Entry _moveRow = new() { Keyboard = Keyboard.Numeric };
    private readonly Label _movePosLabel = new();
    private readonly Entry _movePos = new() { Keyboard = Keyboard.Numeric };
    private readonly Label _currentTitle = new() { FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#0F766E") };
    private readonly Label _currentBox = new() { FontSize = 12, TextColor = Color.FromArgb("#334155"), Text = "—" };
    private readonly Switch _gps = new() { IsToggled = true };
    private readonly Label _status = new();
    private readonly Label _historyTitle = new() { FontAttributes = FontAttributes.Bold, TextColor = Color.FromArgb("#0F766E") };
    private readonly Label _historyBox = new() { FontSize = 12, TextColor = Color.FromArgb("#334155") };
    private readonly Button _sendBtn = new();
    private readonly Button _scanBtn = new() { Text = "Leer GS1", BackgroundColor = Color.FromArgb("#0E7490") };
    private readonly Button _cameraBtn = new() { Text = "Cámara", BackgroundColor = Color.FromArgb("#155E75") };
    private readonly Button _clearBtn = new() { Text = "Sacar plaza", BackgroundColor = Color.FromArgb("#B45309") };
    private readonly Button _chatBtn = new() { Text = "Chat", BackgroundColor = Color.FromArgb("#0F766E") };
    private readonly Button _catalogBtn = new() { Text = "Catálogo", BackgroundColor = Color.FromArgb("#0369A1") };
    private readonly Button _logoutBtn = new() { BackgroundColor = Color.FromArgb("#64748B") };
    private readonly Button _langBtn = new() { BackgroundColor = Colors.Transparent, TextColor = Color.FromArgb("#0F766E") };
    private List<WarehouseDto> _warehouses = [];
    private List<ProductPlacementDto> _placements = [];
    private bool _busy;
    private bool _suppressQtyPreload;
    private bool _qtyDirty;
    private bool _qtyIdentityReady;
    private bool _rebindWarehouse;
    private Guid _qtyWarehouseId;
    private int _qtyRow;
    private int _qtyPos;
    private string? _pendingLot;
    private Guid? _scanMaterialId;

    public MainPage(AppSettings settings, LocService loc, ApiClient api, BrandService brand, IServiceProvider services)
    {
        _settings = settings;
        _loc = loc;
        _api = api;
        _brand = brand;
        _services = services;

        _warehousePicker.SelectedIndexChanged += (_, _) =>
        {
            UpdateLimits();
            if (_warehousePicker.SelectedIndex >= 0 && _warehousePicker.SelectedIndex < _warehouses.Count)
                _settings.LastWarehouseId = _warehouses[_warehousePicker.SelectedIndex].Id.ToString("D");
            if (_rebindWarehouse) return;
            _pendingLot = null;
            PreloadQty();
        };
        _row.TextChanged += (_, _) =>
        {
            if (!_suppressQtyPreload)
                _pendingLot = null;
            PreloadQty();
        };
        _pos.TextChanged += (_, _) =>
        {
            if (!_suppressQtyPreload)
                _pendingLot = null;
            PreloadQty();
        };
        _qty.TextChanged += (_, _) =>
        {
            if (_suppressQtyPreload) return;
            _qtyDirty = true;
        };

        _model.Completed += (_, _) => _bin.Focus();
        _bin.Completed += (_, _) => _color.Focus();
        _bin.TextChanged += (_, _) =>
        {
            _scanMaterialId = null;
            RenderPlacements();
        };
        _color.TextChanged += (_, _) =>
        {
            _scanMaterialId = null;
            RenderPlacements();
        };
        _lot.TextChanged += (_, _) =>
        {
            if (!_qtyDirty)
                PreloadQty(lotChanged: true);
        };
        _color.Completed += (_, _) => _lot.Focus();
        _lot.Completed += (_, _) => _row.Focus();
        _createLotBtn.Clicked += async (_, _) => await CreateLotAsync();
        _row.Completed += (_, _) => _pos.Focus();
        _pos.Completed += async (_, _) => await SendAsync();

        _sendBtn.Clicked += async (_, _) => await SendAsync();
        _scanBtn.Clicked += async (_, _) => await ScanManualAsync();
        _cameraBtn.Clicked += async (_, _) => await ScanCameraAsync();
        _clearBtn.Clicked += async (_, _) => await ClearSlotAsync();
        _chatBtn.Clicked += async (_, _) =>
        {
            if (!_api.CanChatRead) return;
            await Navigation.PushAsync(_services.GetRequiredService<ChatPage>());
        };
        _catalogBtn.Clicked += async (_, _) =>
        {
            if (!_api.IsAdminOrGerente) return;
            await Navigation.PushAsync(_services.GetRequiredService<CatalogImportPage>());
            await ReloadWarehousesAsync();
        };
        _logoutBtn.Clicked += async (_, _) => await LogoutAsync();
        _langBtn.Clicked += async (_, _) =>
        {
            _loc.Toggle();
            ApplyLang();
            await ReloadWarehousesAsync();
            await ReloadHistoryAsync();
        };

        Content = new ScrollView
        {
            Content = new VerticalStackLayout
            {
                Padding = 24,
                Spacing = 12,
                Children =
                {
                    _logo,
                    _titleLabel,
                    _tagLabel,
                    _langBtn,
                    _block,
                    _whLabel,
                    _warehousePicker,
                    _limits,
                    _modelLabel,
                    _model,
                    _binLabel,
                    _bin,
                    _colorLabel,
                    _color,
                    _lotLabel,
                    new HorizontalStackLayout { Spacing = 8, Children = { _lot, _createLotBtn } },
                    new Label { Text = "Cantidad" },
                    _qty,
                    _rowLabel,
                    _row,
                    _posLabel,
                    _pos,
                    _moveRowLabel,
                    _moveRow,
                    _movePosLabel,
                    _movePos,
                    new HorizontalStackLayout
                    {
                        Spacing = 10,
                        Children = { _gps, _gpsLabel }
                    },
                    new HorizontalStackLayout
                    {
                        Spacing = 10,
                        Children = { _scanBtn, _cameraBtn }
                    },
                    _sendBtn,
                    _clearBtn,
                    _chatBtn,
                    _catalogBtn,
                    _logoutBtn,
                    _status,
                    _onlineHint,
                    _currentTitle,
                    _currentBox,
                    _historyTitle,
                    _historyBox,
                }
            }
        };
        ApplyLang();
    }

    private void ApplyLang()
    {
        _brand.Reload();
        var p = _brand.Profile;
        var accent = Color.FromArgb("#0F766E");
        try { if (!string.IsNullOrWhiteSpace(p.Accent)) accent = Color.FromArgb(p.Accent); } catch { /* keep */ }

        _titleLabel.Text = string.IsNullOrWhiteSpace(p.BrandDisplay) ? p.ProductName : p.BrandDisplay;
        _titleLabel.TextColor = accent;
        _tagLabel.Text = p.Tagline;
        _sendBtn.Text = _loc["Send"];
        _sendBtn.IsEnabled = !_busy && _api.CanPark;
        _clearBtn.IsEnabled = !_busy && _api.CanPark;
        _sendBtn.BackgroundColor = accent;
        _chatBtn.Text = "Chat";
        _chatBtn.BackgroundColor = accent;
        _chatBtn.IsVisible = _api.CanChatRead;
        _chatBtn.IsEnabled = _api.CanChatRead && !_busy;
        _catalogBtn.IsVisible = _api.IsAdminOrGerente;
        _catalogBtn.IsEnabled = !_busy && _api.IsAdminOrGerente;
        _logoutBtn.Text = _loc["Logout"];
        _langBtn.Text = _loc["Language"];
        _langBtn.TextColor = accent;
        _historyTitle.TextColor = accent;
        _whLabel.Text = _loc["Warehouse"];
        _modelLabel.Text = _loc["Model"];
        _binLabel.Text = _loc["Bin"];
        _colorLabel.Text = _loc["Color"];
        _rowLabel.Text = _loc["Row"];
        _posLabel.Text = _loc["Position"];
        _lotLabel.Text = _loc["LabelLot"];
        _createLotBtn.Text = _loc["CreateLot"];
        _moveRowLabel.Text = _loc["MoveRow"];
        _movePosLabel.Text = _loc["MovePos"];
        _currentTitle.Text = _loc["CurrentPlacements"];
        _currentTitle.TextColor = accent;
        _gpsLabel.Text = _loc["GpsOn"];
        _onlineHint.Text = _loc["OnlineHint"];
        _historyTitle.Text = _loc["History"];
        _block.Text = _loc["FieldPcOnly"];
        if (_warehouses.Count == 0)
            _block.Text = _loc["NoWarehouses"];
        Title = $"{p.ProductName} · {_settings.DisplayName}";

        if (!string.IsNullOrWhiteSpace(_brand.LogoPath) && File.Exists(_brand.LogoPath))
        {
            _logo.Source = ImageSource.FromFile(_brand.LogoPath);
            _logo.IsVisible = true;
        }
        else
        {
            _logo.Source = null;
            _logo.IsVisible = false;
        }

        UpdateLimits();
    }

    protected override async void OnAppearing()
    {
        base.OnAppearing();
        _sendBtn.IsEnabled = !_busy && _api.CanPark;
        _clearBtn.IsEnabled = !_busy && _api.CanPark;
        _chatBtn.IsVisible = _api.CanChatRead;
        _chatBtn.IsEnabled = _api.CanChatRead && !_busy;
        _catalogBtn.IsVisible = _api.IsAdminOrGerente;
        _catalogBtn.IsEnabled = !_busy && _api.IsAdminOrGerente;
        if (_api.IsAuthenticated && !_api.ClaimsKnown)
        {
            _block.IsVisible = true;
            _block.Text = "Permisos pendientes: esperando /me. No se puede ubicar hasta cargar claims.";
            _status.TextColor = Color.FromArgb("#B45309");
            _status.Text = "Sesion sin claims; reintenta login o espera validacion.";
        }
        else if (_api.IsAuthenticated && _api.ClaimsKnown)
        {
            _block.IsVisible = _warehouses.Count == 0;
        }

        if (_api.IsAuthenticated && _api.CanChatRead)
            await _api.StartChatSessionAsync();
        await ReloadWarehousesAsync();
        await ReloadPlacementsAsync();
        await ReloadHistoryAsync();
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        _sendBtn.IsEnabled = !busy && _api.CanPark;
        _scanBtn.IsEnabled = !busy;
        _cameraBtn.IsEnabled = !busy;
        _clearBtn.IsEnabled = !busy && _api.CanPark;
        _chatBtn.IsEnabled = !busy && _api.CanChatRead;
        _catalogBtn.IsVisible = _api.IsAdminOrGerente;
        _catalogBtn.IsEnabled = !busy && _api.IsAdminOrGerente;
        _logoutBtn.IsEnabled = !busy;
        _langBtn.IsEnabled = !busy;
        _warehousePicker.IsEnabled = !busy && _warehouses.Count > 0;
        _model.IsEnabled = !busy;
        _bin.IsEnabled = !busy;
        _color.IsEnabled = !busy;
        _qty.IsEnabled = !busy;
        _row.IsEnabled = !busy;
        _pos.IsEnabled = !busy;
        _lot.IsEnabled = !busy;
        _moveRow.IsEnabled = !busy;
        _movePos.IsEnabled = !busy;
        _createLotBtn.IsEnabled = !busy && _createLotBtn.IsVisible;
        _gps.IsEnabled = !busy;
    }

    private async Task ReloadWarehousesAsync()
    {
        try
        {
            var prevWh = _warehousePicker.SelectedIndex >= 0 && _warehousePicker.SelectedIndex < _warehouses.Count
                ? _warehouses[_warehousePicker.SelectedIndex].Id
                : (Guid?)null;
            _warehouses = await _api.GetWarehousesAsync();
            _rebindWarehouse = true;
            try
            {
                _warehousePicker.Items.Clear();
                foreach (var w in _warehouses)
                    _warehousePicker.Items.Add($"{w.Name} ({w.Rows}×{w.Columns})");

                if (_warehouses.Count == 0)
                {
                    _block.Text = _loc["NoWarehouses"];
                    _block.IsVisible = true;
                    _warehousePicker.IsEnabled = false;
                }
                else
                {
                    _block.Text = _loc["FieldPcOnly"];
                    _block.IsVisible = true;
                    _warehousePicker.IsEnabled = !_busy;
                    var idx = _warehouses.FindIndex(w => w.Id.ToString("D") == _settings.LastWarehouseId);
                    _warehousePicker.SelectedIndex = idx >= 0 ? idx : 0;
                }
            }
            finally
            {
                _rebindWarehouse = false;
            }
            if (prevWh is Guid before
                && _warehousePicker.SelectedIndex >= 0
                && _warehousePicker.SelectedIndex < _warehouses.Count
                && _warehouses[_warehousePicker.SelectedIndex].Id != before)
                _pendingLot = null;
            UpdateLimits();
        }
        catch (Exception ex)
        {
            _status.Text = _loc.FormatError(ex);
        }
    }

    private async Task ReloadPlacementsAsync()
    {
        try
        {
            _placements = await _api.GetCurrentAsync();
        }
        catch
        {
            _placements = [];
        }

        PreloadQty(fromRefresh: true);
        RenderPlacements();
    }

    private void PreloadQty(bool fromRefresh = false, bool lotChanged = false)
    {
        if (_suppressQtyPreload) return;
        if (_warehousePicker.SelectedIndex < 0 || _warehousePicker.SelectedIndex >= _warehouses.Count) return;
        if (!int.TryParse(_row.Text, out var row) || row < 1) return;
        if (!int.TryParse(_pos.Text, out var pos) || pos < 1) return;
        var wh = _warehouses[_warehousePicker.SelectedIndex];

        // Dirty box wins over refresh. A clean box must still pick up server qty after poll.
        if ((fromRefresh || lotChanged) && _qtyDirty)
            return;

        var sameIdentity = _qtyIdentityReady
            && _qtyWarehouseId == wh.Id
            && _qtyRow == row
            && _qtyPos == pos;
        if (!fromRefresh && !lotChanged && sameIdentity)
            return;

        _qtyWarehouseId = wh.Id;
        _qtyRow = row;
        _qtyPos = pos;
        _qtyIdentityReady = true;

        if (IsHeldOnly(wh.Id, row, pos))
        {
            if (!_qtyDirty)
            {
                _suppressQtyPreload = true;
                try { _qty.Text = ""; }
                finally { _suppressQtyPreload = false; }
            }
            return;
        }

        _suppressQtyPreload = true;
        try
        {
            _qty.Text = FormatSlotQty(QuantityForSelection(wh.Id, row, pos));
            _qtyDirty = false;
        }
        finally
        {
            _suppressQtyPreload = false;
        }
    }

    private List<ProductPlacementDto> SlotRows(Guid warehouseId, int row, int pos) =>
        _placements.Where(v => v.WarehouseId == warehouseId && v.Row == row && v.Position == pos).ToList();

    private bool CellHasHeldStock(Guid warehouseId, int row, int pos) =>
        SlotRows(warehouseId, row, pos).Any(v => v.HasHeldStock);

    private bool IsHeldOnly(Guid warehouseId, int row, int pos)
    {
        var rows = SlotRows(warehouseId, row, pos);
        return rows.Count > 0 && rows.All(v => v.Quantity <= 0) && rows.Any(v => v.HasHeldStock);
    }

    private decimal QuantityForSelection(Guid warehouseId, int row, int pos)
    {
        var rows = SlotRows(warehouseId, row, pos);
        if (rows.Count == 0) return 0;

        var bin = _bin.Text?.Trim() ?? "";
        var dun = _color.Text?.Trim() ?? "";
        var model = _model.Text?.Trim() ?? "";
        var lot = ResolveMobileLot();
        decimal Pick(ProductPlacementDto r) => WarehousePlacementMapper.QuantityOfLot(r.Quantity, r.LotQuantities, lot);

        if (bin.Length > 0)
        {
            var byBin = rows.Where(r => SameCode(r.Bin, bin) || SameCode(r.Color, bin)).ToList();
            if (byBin.Count == 1) return Pick(byBin[0]);
            if (byBin.Count > 1 && model.Length > 0)
            {
                var byModel = byBin.Where(r => SameCode(r.Model, model)).ToList();
                if (byModel.Count == 1) return Pick(byModel[0]);
            }
            if (byBin.Count > 0) return 0;
        }

        if (dun.Length > 0)
        {
            var byDun = rows.Where(r => SameCode(r.Color, dun) || SameCode(r.Bin, dun)).ToList();
            if (byDun.Count == 1) return Pick(byDun[0]);
            if (byDun.Count > 0) return 0;
        }

        if (model.Length > 0)
        {
            var byModel = rows.Where(r => SameCode(r.Model, model)).ToList();
            if (byModel.Count == 1) return Pick(byModel[0]);
            return 0;
        }

        return rows.Count == 1 ? Pick(rows[0]) : 0;
    }

    private string? ResolveMobileLot()
    {
        var typed = _lot.Text?.Trim();
        if (!string.IsNullOrEmpty(typed)) return typed;
        return string.IsNullOrWhiteSpace(_pendingLot) ? null : _pendingLot.Trim();
    }

    private decimal CurrentAvailable(Guid warehouseId, int row, int pos) =>
        QuantityForSelection(warehouseId, row, pos);

    private static bool SameCode(string? a, string? b)
    {
        var left = (a ?? "").Trim();
        var right = (b ?? "").Trim();
        if (left.Length == 0 || right.Length == 0 || left == "—")
            return false;
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatQty(decimal q) =>
        q == decimal.Truncate(q)
            ? decimal.Truncate(q).ToString(CultureInfo.InvariantCulture)
            : q.ToString("0.##", CultureInfo.InvariantCulture);

    private static string FormatSlotQty(decimal q)
    {
        if (q <= 0) return "1";
        var whole = decimal.Truncate(q);
        if (whole > int.MaxValue) whole = int.MaxValue;
        if (whole < 1) return "0";
        return decimal.ToInt32(whole).ToString(CultureInfo.InvariantCulture);
    }

    private async Task ReloadHistoryAsync()
    {
        try
        {
            var rows = await _api.GetHistoryAsync(null, 8);
            if (rows.Count == 0)
            {
                _historyBox.Text = "—";
                return;
            }

            _historyBox.Text = string.Join("\n", rows.Select(r =>
            {
                var color = string.IsNullOrWhiteSpace(r.Color) ? "" : $" · {r.Color}";
                return $"{r.CreatedAtUtc.ToLocalTime():g}  {r.Model}  {r.Bin} {r.Color}  ×{r.Quantity:0}  {r.Row}/{r.Position}";
            }));
        }
        catch
        {
            _historyBox.Text = "—";
        }
    }

    private void UpdateLimits()
    {
        if (_warehousePicker.SelectedIndex < 0 || _warehousePicker.SelectedIndex >= _warehouses.Count)
        {
            _limits.Text = "";
            return;
        }
        var w = _warehouses[_warehousePicker.SelectedIndex];
        _limits.Text = $"{_loc["Limits"]}: {_loc["Row"]} 1–{w.Rows} · {_loc["Position"]} 1–{w.Columns}";
    }

    private async Task SendAsync()
    {
        if (_busy) return;
        try
        {
            if (!_api.ClaimsKnown || !_api.CanPark)
            {
                _status.TextColor = Color.FromArgb("#B45309");
                _status.Text = _loc["NeedPermission"];
                return;
            }

            if (_warehouses.Count == 0)
            {
                _status.Text = _loc["NoWarehouses"];
                return;
            }
            if (_warehousePicker.SelectedIndex < 0)
            {
                _status.Text = _loc["Warehouse"];
                return;
            }

            var wh = _warehouses[_warehousePicker.SelectedIndex];
            var model = _model.Text?.Trim() ?? "";
            if (model.Length < 1)
            {
                _status.Text = _loc["NeedModel"];
                return;
            }

            var bin = _bin.Text?.Trim() ?? "";
            var dun = _color.Text?.Trim() ?? "";
            if (bin.Length < 8 && dun.Length < 8)
            {
                _status.Text = _loc["BinMin4"];
                return;
            }
            if (!int.TryParse(_row.Text, out var row) || !int.TryParse(_pos.Text, out var pos) || row < 1 || pos < 1)
            {
                _status.Text = _loc["SlotInvalid"];
                return;
            }
            if (wh.Rows > 0 && (row > wh.Rows || pos > wh.Columns))
            {
                _status.Text = _limits.Text;
                return;
            }
            if (CellHasHeldStock(wh.Id, row, pos))
            {
                _status.TextColor = Color.FromArgb("#B45309");
                _status.Text = _loc["Err_position_has_held_stock"];
                return;
            }
            if (!TryParseParkQty(_qty.Text, out var qty))
            {
                _status.TextColor = Color.FromArgb("#B91C1C");
                _status.Text = _loc["Err_qty_invalid"];
                return;
            }

            int? moveRow = int.TryParse(_moveRow.Text, out var mr) && mr > 0 ? mr : null;
            int? movePos = int.TryParse(_movePos.Text, out var mp) && mp > 0 ? mp : null;
            if (OtherOccupant(wh.Id, row, pos, bin, dun) && (moveRow is null || movePos is null))
            {
                _status.TextColor = Color.FromArgb("#B45309");
                _status.Text = _loc["Err_slot_occupied"];
                return;
            }

            var currentQty = CurrentAvailable(wh.Id, row, pos);
            var accept = await DisplayAlert(
                _loc["Confirm"],
                string.Format(_loc["ParkConfirm"], model, row, pos, FormatQty(currentQty), qty),
                _loc["Yes"],
                _loc["No"]);
            if (!accept) return;

            if ((decimal)qty < currentQty)
            {
                var reduce = await DisplayAlert(
                    _loc["Confirm"],
                    string.Format(_loc["ParkReduceConfirm"], FormatQty(currentQty - qty)),
                    _loc["Yes"],
                    _loc["No"]);
                if (!reduce) return;
            }

            SetBusy(true);
            _status.Text = _loc["Busy"];

            double? lat = null, lng = null;
            if (_gps.IsToggled)
            {
                try
                {
                    var status = await Permissions.CheckStatusAsync<Permissions.LocationWhenInUse>();
                    if (status != PermissionStatus.Granted)
                        status = await Permissions.RequestAsync<Permissions.LocationWhenInUse>();
                    if (status == PermissionStatus.Granted)
                    {
                        var loc = await Geolocation.Default.GetLocationAsync(new GeolocationRequest(GeolocationAccuracy.Medium, TimeSpan.FromSeconds(8)));
                        if (loc is not null) { lat = loc.Latitude; lng = loc.Longitude; }
                    }
                }
                catch { /* send without GPS */ }
            }

            await _api.PlaceProductAsync(new ProductPlacementRequest
            {
                WarehouseId = wh.Id,
                Model = model,
                Ean = bin,
                Dun = string.IsNullOrWhiteSpace(dun) ? null : dun,
                Quantity = qty,
                Row = row,
                Position = pos,
                MoveRow = moveRow,
                MovePosition = movePos,
                Lot = ResolveMobileLot(),
                Latitude = lat,
                Longitude = lng
            });
            _settings.LastWarehouseId = wh.Id.ToString("D");
            _pendingLot = null;
            _qtyDirty = false;
            _status.TextColor = Color.FromArgb("#15803D");
            _status.Text = _loc["Success"];
            _suppressQtyPreload = true;
            try
            {
                _bin.Text = "";
                _row.Text = "";
                _pos.Text = "";
                _qty.Text = qty.ToString(CultureInfo.InvariantCulture);
            }
            finally
            {
                _suppressQtyPreload = false;
            }
            await ReloadHistoryAsync();
            await ReloadPlacementsAsync();
            _bin.Focus();
            try { Vibration.Default.Vibrate(TimeSpan.FromMilliseconds(40)); } catch { /* optional */ }
        }
        catch (Exception ex)
        {
            _status.TextColor = Color.FromArgb("#B91C1C");
            _status.Text = _loc.FormatError(ex);
            if (string.Equals(ex.Message, "permission_denied", StringComparison.OrdinalIgnoreCase))
            {
                _block.Text = _loc["FieldPcOnly"];
                _block.IsVisible = true;
            }
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ScanManualAsync()
    {
        var code = !string.IsNullOrWhiteSpace(_bin.Text) ? _bin.Text!.Trim()
            : (_color.Text?.Trim() ?? "");
        if (code.Length == 0)
        {
            _status.Text = "Introduce EAN/DUN o usa la cámara.";
            return;
        }

        await ApplyScanCodeAsync(code);
    }

    private async Task ScanCameraAsync()
    {
        try
        {
            var cam = await Permissions.RequestAsync<Permissions.Camera>();
            if (cam != PermissionStatus.Granted)
            {
                _status.Text = "Sin permiso de cámara.";
                return;
            }

            var page = new BarcodeScanPage();
            await Navigation.PushAsync(page);
            var code = await page.WaitResultAsync();
            if (string.IsNullOrWhiteSpace(code)) return;
            await ApplyScanCodeAsync(code);
        }
        catch (Exception ex)
        {
            _status.TextColor = Color.FromArgb("#B91C1C");
            _status.Text = ex.Message;
        }
    }

    private async Task ApplyScanCodeAsync(string code)
    {
        if (_busy) return;
        SetBusy(true);
        try
        {
            var hit = await _api.ScanAsync(code);
            if (hit is null)
            {
                if (code.Length == 14) _color.Text = code;
                else _bin.Text = code;
                _status.Text = "Código nuevo (no está en Logi todavía).";
                return;
            }

            if (hit.Kind is "Scale" or "Dimensioner" or "Infrared" or "Rfid")
            {
                _status.TextColor = hit.Stable == false ? Color.FromArgb("#B45309") : Color.FromArgb("#15803D");
                _status.Text = string.IsNullOrWhiteSpace(hit.ResolvedLabel) ? hit.Kind : hit.ResolvedLabel;
                return;
            }

            if (string.Equals(hit.Kind, "SSCC", StringComparison.OrdinalIgnoreCase))
            {
                _status.TextColor = Color.FromArgb("#B45309");
                _status.Text = "SSCC no se ubica aquí; usa flujo de packing.";
                return;
            }

            if (!string.IsNullOrWhiteSpace(hit.ResolvedLabel))
            {
                var parts = hit.ResolvedLabel.Split('·', 2);
                if (parts.Length == 2)
                    _model.Text = parts[1].Trim();
                else
                    _model.Text = hit.ResolvedLabel;
            }

            if (hit.Gtin?.Length == 13) _bin.Text = hit.Gtin;
            else if (hit.Gtin?.Length == 14) _color.Text = hit.Gtin;
            else if (string.IsNullOrWhiteSpace(hit.Gtin14) && code.Length >= 13) _bin.Text = code;
            if (!string.IsNullOrWhiteSpace(hit.Gtin14)) _color.Text = hit.Gtin14;
            if (!string.IsNullOrWhiteSpace(hit.Lot)) _lot.Text = hit.Lot.Trim();
            await RefreshRequiresLotAsync(hit.ResolvedId);
            RenderPlacements();

            if (WarehousePlacementMapper.QuantityFromScan(hit.ScannedQuantity, hit.BaseUnits) is int scannedUnits)
            {
                _qty.Text = scannedUnits.ToString(CultureInfo.InvariantCulture);
                _qtyDirty = true;
            }

            _pendingLot = string.IsNullOrWhiteSpace(hit.Lot) ? null : hit.Lot.Trim();
            _status.TextColor = Color.FromArgb("#15803D");
            _status.Text = _pendingLot is null
                ? $"GS1 OK · {hit.Kind}"
                : $"GS1 OK · lote {_pendingLot}";
        }
        catch (Exception ex)
        {
            _status.TextColor = Color.FromArgb("#B91C1C");
            _status.Text = _loc.FormatError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task ClearSlotAsync()
    {
        if (_busy) return;
        if (!_api.ClaimsKnown || !_api.CanPark)
        {
            _status.Text = _loc["NeedPermission"];
            return;
        }

        if (_warehousePicker.SelectedIndex < 0 || _warehousePicker.SelectedIndex >= _warehouses.Count)
        {
            _status.Text = _loc["Warehouse"];
            return;
        }

        if (!int.TryParse(_row.Text, out var row) || !int.TryParse(_pos.Text, out var pos) || row < 1 || pos < 1)
        {
            _status.Text = _loc["SlotInvalid"];
            return;
        }

        var whHeld = _warehouses[_warehousePicker.SelectedIndex];
        var code = _bin.Text?.Trim() ?? "";
        if (code.Length == 0)
            code = _color.Text?.Trim() ?? "";

        Guid? onlyMaterial = null;
        if (code.Length > 0)
        {
            try
            {
                var hit = await _api.ScanAsync(code);
                if (hit?.Kind is "Scale" or "Dimensioner" or "Infrared" or "Rfid")
                {
                    _status.Text = string.IsNullOrWhiteSpace(hit.ResolvedLabel) ? hit.Kind : hit.ResolvedLabel;
                    return;
                }

                if (hit?.ResolvedId is Guid resolved
                    && resolved != Guid.Empty
                    && !string.Equals(hit.Kind, "SSCC", StringComparison.OrdinalIgnoreCase))
                    onlyMaterial = resolved;
            }
            catch (Exception ex)
            {
                _status.TextColor = Color.FromArgb("#B91C1C");
                _status.Text = _loc.FormatError(ex);
                return;
            }

            if (onlyMaterial is null)
            {
                _status.TextColor = Color.FromArgb("#B91C1C");
                _status.Text = _loc["Err_material_not_found"];
                return;
            }

            if (SlotRows(whHeld.Id, row, pos).Any(v =>
                    (SameCode(v.Bin, code) || SameCode(v.Color, code)) && v.HasHeldStock))
            {
                _status.TextColor = Color.FromArgb("#B45309");
                _status.Text = _loc["Err_position_has_held_stock"];
                return;
            }
        }
        else if (CellHasHeldStock(whHeld.Id, row, pos))
        {
            _status.TextColor = Color.FromArgb("#B45309");
            _status.Text = _loc["Err_position_has_held_stock"];
            return;
        }

        var label = string.IsNullOrWhiteSpace(_model.Text) ? code : _model.Text.Trim();
        var prompt = onlyMaterial is Guid
            ? string.Format(_loc["UnparkConfirmOne"], row, pos, label)
            : string.Format(_loc["UnparkConfirmAll"], row, pos);
        var accept = await DisplayAlert(
            _loc["Confirm"],
            prompt,
            _loc["Yes"],
            _loc["No"]);
        if (!accept) return;

        SetBusy(true);
        _status.Text = _loc["Busy"];
        try
        {
            var wh = _warehouses[_warehousePicker.SelectedIndex];
            await _api.ClearSlotAsync(wh.Id, row, pos, onlyMaterial);
            _status.TextColor = Color.FromArgb("#15803D");
            _status.Text = _loc["UnparkOk"];
            await ReloadHistoryAsync();
            await ReloadPlacementsAsync();
        }
        catch (Exception ex)
        {
            _status.TextColor = Color.FromArgb("#B91C1C");
            _status.Text = _loc.FormatError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task LogoutAsync()
    {
        if (_busy) return;
        var accept = await DisplayAlert(_loc["Confirm"], _loc["LogoutConfirm"], _loc["Yes"], _loc["No"]);
        if (!accept) return;
        SetBusy(true);
        try
        {
            await _api.LogoutAsync();
            Application.Current!.MainPage = new NavigationPage(_services.GetRequiredService<LoginPage>());
        }
        finally
        {
            SetBusy(false);
        }
    }

    private static bool TryParseParkQty(string? text, out int qty)
    {
        qty = 0;
        if (!decimal.TryParse((text ?? "").Trim(), NumberStyles.Number, CultureInfo.InvariantCulture, out var value))
            return false;
        if (value < 1 || value != decimal.Truncate(value) || value > int.MaxValue)
            return false;
        qty = (int)value;
        return true;
    }

    private void RenderPlacements()
    {
        IEnumerable<ProductPlacementDto> rows = _placements;
        var code = _bin.Text?.Trim() ?? "";
        if (code.Length == 0)
            code = _color.Text?.Trim() ?? "";
        if (code.Length > 0)
            rows = rows.Where(r => SameCode(r.Bin, code) || SameCode(r.Color, code));
        var list = rows.Take(12).ToList();
        _currentBox.Text = list.Count == 0
            ? "—"
            : string.Join("\n", list.Select(r =>
                $"{r.WarehouseName}  {r.Model}  {r.Bin}  ×{FormatQty(r.Quantity)}  lote {r.Lot ?? "—"}  {r.Row}/{r.Position}"));
    }

    private bool OtherOccupant(Guid warehouseId, int row, int pos, string bin, string dun)
    {
        foreach (var line in SlotRows(warehouseId, row, pos))
        {
            if (line.Quantity <= 0 && !line.HasHeldStock) continue;
            if (SameCode(line.Bin, bin) || SameCode(line.Color, bin)
                || SameCode(line.Bin, dun) || SameCode(line.Color, dun))
                continue;
            return true;
        }

        return false;
    }

    private async Task RefreshRequiresLotAsync(Guid? materialId)
    {
        _scanMaterialId = materialId;
        var requires = false;
        if (materialId is Guid id)
        {
            try
            {
                var mat = await _api.FindMaterialAsync(id);
                requires = mat?.RequiresLot == true;
            }
            catch
            {
                requires = false;
            }
        }

        _createLotBtn.IsVisible = requires;
        _createLotBtn.IsEnabled = requires && !_busy;
    }

    private async Task CreateLotAsync()
    {
        if (_busy) return;
        if (_scanMaterialId is not Guid id)
        {
            _status.TextColor = Color.FromArgb("#B91C1C");
            _status.Text = _loc["Err_material_not_found"];
            return;
        }

        var code = _lot.Text?.Trim() ?? "";
        if (code.Length == 0)
        {
            _status.TextColor = Color.FromArgb("#B91C1C");
            _status.Text = _loc["Err_lot_required"];
            return;
        }

        SetBusy(true);
        try
        {
            var created = await _api.CreateLotAsync(id, code);
            _lot.Text = string.IsNullOrWhiteSpace(created.Code) ? code : created.Code;
            _pendingLot = _lot.Text.Trim();
            _status.TextColor = Color.FromArgb("#15803D");
            _status.Text = _pendingLot;
        }
        catch (Exception ex)
        {
            _status.TextColor = Color.FromArgb("#B91C1C");
            _status.Text = _loc.FormatError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }
}
