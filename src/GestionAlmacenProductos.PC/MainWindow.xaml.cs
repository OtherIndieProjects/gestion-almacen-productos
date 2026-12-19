using System.Collections.ObjectModel;
using System.Text.Json;
using System.Globalization;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using GestionAlmacenProductos.PC.Localization;
using GestionAlmacenProductos.PC.Ui;
using GestionAlmacenProductos.Shared.Branding;
using GestionAlmacenProductos.Shared.Dtos;
using GestionAlmacenProductos.Shared.Logi;

namespace GestionAlmacenProductos.PC;

public partial class MainWindow : Window
{
    private readonly PcRuntime _rt = PcRuntime.Instance;
    private readonly ScalePort _scale;
    private readonly DispatcherTimer _refreshTimer = new() { Interval = TimeSpan.FromSeconds(8) };
    private readonly ObservableCollection<WarehouseRowVm> _warehouses = [];
    private readonly ObservableCollection<UserRowVm> _users = [];
    private readonly ObservableCollection<ProductRowVm> _current = [];
    private readonly ObservableCollection<ProductRowVm> _history = [];
    private readonly ObservableCollection<ActivityRowVm> _registros = [];
    private bool _refreshing;
    private bool _busy;
    private bool _helpWired;
    private DispatcherTimer? _actionToastTimer;
    private string? _pendingLogoPath;
    private int _chatUnread;
    private ChatWindow? _openChat;
    private string? _pendingLot;
    private Guid? _parkMaterialId;
    private bool _parkRequiresLot;
    private bool _suppressParkQty;
    private bool _parkQtyDirty;
    private bool _parkQtyIdentityReady;
    private bool _rebindParkWarehouse;
    private Guid _parkQtyWarehouseId;
    private int _parkQtyRow;
    private int _parkQtyPos;

    public MainWindow()
    {
        InitializeComponent();
        _scale = new ScalePort(line => Dispatcher.BeginInvoke(() => AcceptScaleLine(line)));
        WarehousesGrid.ItemsSource = _warehouses;
        UsersGrid.ItemsSource = _users;
        CurrentGrid.ItemsSource = _current;
        HistoryGrid.ItemsSource = _history;
        RegistrosGrid.ItemsSource = _registros;
        HistoryFilter.TextChanged += (_, _) => ScheduleFilterRefresh();
        ParkRowBox.TextChanged += (_, _) =>
        {
            if (!_suppressParkQty)
                ClearPendingLot();
            PreloadParkQty();
        };
        ParkPosBox.TextChanged += (_, _) =>
        {
            if (!_suppressParkQty)
                ClearPendingLot();
            PreloadParkQty();
        };
        ParkQtyBox.TextChanged += (_, _) =>
        {
            if (_suppressParkQty) return;
            _parkQtyDirty = true;
        };
        ParkBinBox.TextChanged += (_, _) =>
        {
            if (!_suppressParkQty)
                _parkMaterialId = null;
        };
        ParkColorBox.TextChanged += (_, _) =>
        {
            if (!_suppressParkQty)
                _parkMaterialId = null;
        };
        ParkLotBox.TextChanged += (_, _) =>
        {
            if (_suppressParkQty || _parkQtyDirty) return;
            PreloadParkQty(lotChanged: true);
        };
        RegistrosFilter.TextChanged += (_, _) => ScheduleFilterRefresh();
        RegistrosKindBox.SelectionChanged += (_, _) =>
        {
            if (!IsLoaded) return;
            _ = RefreshDataAsync();
        };
        _rt.ChatHub.MessageReceived += OnSessionChatMessage;
        _rt.OpsHub.StockChanged += () => Dispatcher.InvokeAsync(async () =>
        {
            _rt.Client.ForgetStock();
            await RefreshDataAsync();
        });
        ChatToast.Handler = (title, body) => ShowActionStatus($"{title}: {body}", ok: true);
        InitMapUi();
        InitLabelsUi();
        ApplyBrandToChrome();
        UpdateChatBadge();
        ApplyLanguage();
        WireInfoHelp();
        ApplyAuthNavVisibility();
        ShowPanel(PanelConnection);
    }

    private void ApplyBrandToChrome()
    {
        var brand = _rt.Brand;
        BrandTheme.Apply(Application.Current, brand);
        SidebarRoot.Background = BrandTheme.SidebarGradient(brand);
        BrandText.Text = brand.BrandDisplay;
        TaglineText.Text = brand.Tagline;
        SetLogoImage(BrandLogoImage, _rt.BrandLogoPath);
        LoadBrandEditorFields();
        UpdateWindowTitle();
    }

    private void LoadBrandEditorFields()
    {
        var b = _rt.Brand;
        BrandProductBox.Text = b.ProductName;
        BrandDisplayBox.Text = b.BrandDisplay;
        BrandAppTitleBox.Text = b.AppTitle;
        BrandTaglineBox.Text = b.Tagline;
        BrandAccentBox.Text = b.Accent;
        BrandAccentDeepBox.Text = b.AccentDeep;
        SetLogoImage(BrandPreviewImage, _pendingLogoPath ?? _rt.BrandLogoPath);
        BrandPathHintText.Text = $"{Loc.Instance["BrandPathHint"]}\n{_rt.BrandWriteDirectory}";
    }

    private static void SetLogoImage(System.Windows.Controls.Image image, string? path)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            image.Source = null;
            image.Visibility = Visibility.Collapsed;
            return;
        }

        try
        {
            var bmp = new BitmapImage();
            bmp.BeginInit();
            bmp.CacheOption = BitmapCacheOption.OnLoad;
            bmp.UriSource = new Uri(path, UriKind.Absolute);
            bmp.EndInit();
            bmp.Freeze();
            image.Source = bmp;
            image.Visibility = Visibility.Visible;
        }
        catch
        {
            image.Source = null;
            image.Visibility = Visibility.Collapsed;
        }
    }

    private void Window_PreviewKeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.F5)
        {
            e.Handled = true;
            _ = RefreshDataAsync();
        }
    }

    private void WhCreateFields_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            CreateWarehouse_Click(sender, e);
        }
    }

    private DispatcherTimer? _filterDebounce;

    private void ScheduleFilterRefresh()
    {
        if (!IsLoaded) return;
        _filterDebounce ??= new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
        _filterDebounce.Stop();
        _filterDebounce.Tick -= FilterDebounce_Tick;
        _filterDebounce.Tick += FilterDebounce_Tick;
        _filterDebounce.Start();
    }

    private async void FilterDebounce_Tick(object? sender, EventArgs e)
    {
        _filterDebounce?.Stop();
        await RefreshDataAsync();
    }

    private async void Window_Loaded(object sender, RoutedEventArgs e)
    {
        ServerUrlBox.Text = _rt.Settings.ServerUrl;
        UsernameBox.Text = _rt.Settings.Username;
        ScalePortBox.Text = _rt.Settings.ScalePort;
        ScaleBaudBox.Text = _rt.Settings.ScaleBaud.ToString(CultureInfo.InvariantCulture);
        LabelPrinterBox.Text = _rt.Settings.LabelPrinter;
        ApplyScalePort();
        UpdateSessionStatus();
        if (_rt.Client.IsAuthenticated)
        {
            try
            {
                if (await _rt.Client.ValidateSessionAsync())
                {
                    _rt.PersistSession();
                    await StartChatSessionAsync();
                    await RefreshDataAsync();
                }
                else
                {
                    await StopChatSessionAsync();
                    _rt.Client.ClearSession();
                    _rt.Settings.ClearSession();
                    _rt.Settings.Save();
                    UpdateSessionStatus();
                }
            }
            catch { /* ignore */ }
        }
        _ = _rt.OpsHub.ConnectAsync();
        if (string.IsNullOrWhiteSpace(_rt.Settings.ProductProfile))
        {
            NavProfile.IsChecked = true;
        }

        ApplySectorVisibility();
    }

    private void ChooseProfile_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not Button button || button.Tag is not string profile)
        {
            return;
        }

        _rt.Settings.ProductProfile = profile;
        _rt.Settings.Save();
        ProfileCurrentText.Text = "Tipo actual: " + profile;
        ApplySectorVisibility();
    }

    private void ApplySectorVisibility()
    {
        var profile = _rt.Settings.ProductProfile;
        SectorFoodFields.Visibility = ProductProfile.ShowsFood(profile) ? Visibility.Visible : Visibility.Collapsed;
        SectorChemicalFields.Visibility = ProductProfile.ShowsChemical(profile) ? Visibility.Visible : Visibility.Collapsed;
        SectorSerialFields.Visibility = ProductProfile.ShowsSerial(profile) ? Visibility.Visible : Visibility.Collapsed;
        var cold = ProductProfile.ShowsCold(profile);
        SectorColdFields.Visibility = cold ? Visibility.Visible : Visibility.Collapsed;
        SectorColdActions.Visibility = cold ? Visibility.Visible : Visibility.Collapsed;
    }

    private async Task LoadSectorAsync()
    {
        if (!_rt.Client.IsAuthenticated)
        {
            return;
        }

        ApplySectorVisibility();
        try
        {
            SectorMaterialBox.ItemsSource = await _rt.Client.ListMaterialsAsync();
            var devices = await _rt.Client.ListDevicesAsync("productos");
            SectorDeviceBox.ItemsSource = devices;
            if (_warehouses.Count > 0)
            {
                SectorLocationBox.ItemsSource = await _rt.Client.ListLocationsAsync(_warehouses[0].Id);
            }

            var rows = await _rt.Client.ListOpenExcursionsAsync();
            ExcursionGrid.ItemsSource = rows;
            SectorStatusText.Text = rows.Count == 0 ? "No hay excursiones abiertas." : "";
        }
        catch (Exception ex)
        {
            SectorStatusText.Text = ex.Message;
        }
    }

    private async void SaveSector_Click(object sender, RoutedEventArgs e)
    {
        if (SectorMaterialBox.SelectedItem is not LogiMaterialRow material)
        {
            SectorStatusText.Text = "Elige un material.";
            return;
        }

        try
        {
            var current = await _rt.Client.GetHandlingAsync(material.Id);
            var profile = _rt.Settings.ProductProfile;
            await _rt.Client.SaveHandlingAsync(material.Id, new
            {
                tempClass = (SectorTempBox.SelectedItem as ComboBoxItem)?.Content?.ToString() ?? JsonText(current, "tempClass"),
                minCelsius = ParseDec(SectorMinBox.Text) ?? JsonDec(current, "minCelsius"),
                maxCelsius = ParseDec(SectorMaxBox.Text) ?? JsonDec(current, "maxCelsius"),
                maxMinutesOut = int.TryParse(SectorMinutesBox.Text, out var minutes) ? minutes : JsonInt(current, "maxMinutesOut"),
                minHumidity = JsonDec(current, "minHumidity"),
                maxHumidity = JsonDec(current, "maxHumidity"),
                allergens = ProductProfile.ShowsFood(profile) ? Empty(SectorAllergensBox.Text) : JsonText(current, "allergenList"),
                catchWeight = ProductProfile.ShowsFood(profile) ? SectorCatchBox.IsChecked == true : JsonBool(current, "catchWeight"),
                requiresSerial = ProductProfile.ShowsSerial(profile) ? SectorSerialBox.Text.Trim().Length > 0 : JsonBool(current, "requiresSerial"),
                unNumber = ProductProfile.ShowsChemical(profile) ? Empty(SectorUnBox.Text) : JsonText(current, "unNumber"),
                shippingName = ProductProfile.ShowsChemical(profile) ? Empty(SectorShippingBox.Text) : JsonText(current, "shippingName"),
                technicalName = JsonText(current, "technicalName"),
                adrClass = JsonText(current, "adrClass"),
                subsidiaryHazard = JsonText(current, "subsidiaryHazard"),
                classificationCode = JsonText(current, "classificationCode"),
                labels = JsonText(current, "labels"),
                packingGroup = JsonText(current, "packingGroup"),
                limitedQuantity = JsonText(current, "limitedQuantity"),
                exceptedQuantity = JsonText(current, "exceptedQuantity"),
                transportCategory = JsonInt(current, "transportCategory"),
                tunnelCode = JsonText(current, "tunnelCode"),
                kemlerNumber = JsonText(current, "kemlerNumber"),
                environmentallyHazardous = JsonBool(current, "environmentallyHazardous"),
                casNumber = JsonText(current, "casNumber"),
                ecNumber = JsonText(current, "ecNumber"),
                signalWord = JsonText(current, "signalWord"),
                hazardStatements = JsonText(current, "hazardStatements"),
                precautionaryStatements = JsonText(current, "precautionaryStatements"),
                pictograms = JsonText(current, "pictograms"),
                storageClass = ProductProfile.ShowsChemical(profile) ? Empty(SectorStorageBox.Text) : JsonText(current, "storageClass"),
                waterHazardClass = JsonText(current, "waterHazardClass"),
                flashPointC = JsonDec(current, "flashPointC"),
                physicalState = JsonText(current, "physicalState"),
                sdsReference = JsonText(current, "sdsReference"),
                sdsRevision = JsonText(current, "sdsRevision"),
            });
            if (SectorSerialBox.Text.Trim().Length > 0)
            {
                await _rt.Client.SetSerialAsync(material.Id, SectorSerialBox.Text.Trim(), "stored");
            }

            SectorStatusText.Text = "Ficha guardada.";
        }
        catch (Exception ex)
        {
            SectorStatusText.Text = ex.Message;
        }
    }

    private async void BindSensor_Click(object sender, RoutedEventArgs e)
    {
        if (SectorDeviceBox.SelectedItem is not DevicePick device || SectorLocationBox.SelectedItem is not LogiLocationRow location)
        {
            SectorStatusText.Text = "Elige la sonda y el hueco.";
            return;
        }

        try
        {
            await _rt.Client.BindSensorAsync(device.Id, location.Id);
            SectorStatusText.Text = "Sonda atada a " + location.Code + ".";
        }
        catch (Exception ex)
        {
            SectorStatusText.Text = ex.Message;
        }
    }

    private async void AddReading_Click(object sender, RoutedEventArgs e)
    {
        SectorStatusText.Text = "La lectura usa la sonda ya atada. Ata primero dispositivo y hueco, y anota los grados.";
        if (SectorDeviceBox.SelectedItem is not DevicePick || SectorLocationBox.SelectedItem is not LogiLocationRow location)
        {
            return;
        }

        if (!decimal.TryParse(SectorCelsiusBox.Text.Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var celsius))
        {
            SectorStatusText.Text = "Indica los grados.";
            return;
        }

        try
        {
            var sensorId = await _rt.Client.BindSensorAsync(((DevicePick)SectorDeviceBox.SelectedItem).Id, location.Id);
            await _rt.Client.AddReadingAsync(sensorId, celsius, null);
            ExcursionGrid.ItemsSource = await _rt.Client.ListOpenExcursionsAsync();
            SectorStatusText.Text = "Lectura registrada.";
        }
        catch (Exception ex)
        {
            SectorStatusText.Text = ex.Message;
        }
    }

    private async void WarehousesGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (WarehousesGrid.SelectedItem is not WarehouseRowVm warehouse || !_rt.Client.IsAuthenticated)
        {
            return;
        }

        try
        {
            ZoneLocationBox.ItemsSource = await _rt.Client.ListLocationsAsync(warehouse.Id);
        }
        catch (Exception ex)
        {
            ActionStatusText.Text = ex.Message;
            ActionStatusText.Visibility = Visibility.Visible;
        }
    }

    private async void SaveZone_Click(object sender, RoutedEventArgs e)
    {
        if (ZoneLocationBox.SelectedItem is not LogiLocationRow location)
        {
            return;
        }

        try
        {
            await _rt.Client.SaveLocationHandlingAsync(location.Id, new
            {
                tempClass = (ZoneTempBox.SelectedItem as ComboBoxItem)?.Content?.ToString(),
                allergenFree = ZoneAllergenFreeBox.IsChecked == true,
                storageClass = Empty(ZoneStorageBox.Text),
                maxQuantity = ParseDec(ZoneMaxBox.Text),
            });
            ActionStatusText.Text = "Zona guardada.";
            ActionStatusText.Visibility = Visibility.Visible;
        }
        catch (Exception ex)
        {
            ActionStatusText.Text = ex.Message;
            ActionStatusText.Visibility = Visibility.Visible;
        }
    }

    private static string? Empty(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? JsonText(JsonElement row, string name) =>
        row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var value) && value.ValueKind != JsonValueKind.Null
            ? value.ToString()
            : null;

    private static decimal? JsonDec(JsonElement row, string name) =>
        row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var value) && value.TryGetDecimal(out var number) ? number : null;

    private static int? JsonInt(JsonElement row, string name) =>
        row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var value) && value.TryGetInt32(out var number) ? number : null;

    private static bool JsonBool(JsonElement row, string name) =>
        row.ValueKind == JsonValueKind.Object && row.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.True;

    private static decimal? ParseDec(string? value) =>
        decimal.TryParse((value ?? "").Trim(), System.Globalization.NumberStyles.Number, System.Globalization.CultureInfo.InvariantCulture, out var number)
            ? number
            : null;

    private void Window_Closing(object sender, System.ComponentModel.CancelEventArgs e)
    {
        _refreshTimer.Stop();
        _rt.ChatHub.MessageReceived -= OnSessionChatMessage;
        _ = StopChatSessionAsync();
        SaveSettingsFromUi(true);
        _scale.Dispose();
    }

    private void ApplyLanguage()
    {
        var L = Loc.Instance;
        BrandText.Text = _rt.Brand.BrandDisplay;
        TaglineText.Text = _rt.Brand.Tagline;
        LangButton.Content = L["Language"];
        NavConnection.Content = L["NavConnection"];
        NavBrand.Content = L["NavBrand"];
        NavProfile.Content = "Tipo de producto";
        NavSector.Content = "Ficha y frío";
        NavWarehouses.Content = L["NavWarehouses"];
        NavCurrent.Content = L["NavCurrent"];
        NavLabels.Content = L["NavLabels"];
        NavMap.Content = L["NavMap"];
        NavHistory.Content = L["NavHistory"];
        NavRegistros.Content = L["NavRegistros"];
        NavUsers.Content = L["NavUsers"];
        BrandHintText.Text = L["BrandHint"];
        LblBrandProduct.Text = L["BrandProduct"];
        LblBrandDisplay.Text = L["BrandDisplay"];
        LblBrandAppTitle.Text = L["BrandAppTitle"];
        LblBrandTagline.Text = L["BrandTagline"];
        LblBrandAccent.Text = L["BrandAccent"];
        LblBrandAccentDeep.Text = L["BrandAccentDeep"];
        BrandPickLogoButton.Content = L["BrandPickLogo"];
        BrandClearLogoButton.Content = L["BrandClearLogo"];
        BrandSaveButton.Content = L["BrandSave"];
        BrandResetButton.Content = L["BrandReset"];
        BrandOpenFolderButton.Content = L["BrandOpenFolder"];
        BrandPathHintText.Text = $"{L["BrandPathHint"]}\n{_rt.BrandWriteDirectory}";
        ApplyMapLanguage(L);
        LblServerUrl.Text = L["ServerUrl"];
        LblScalePort.Text = L["ScalePort"];
        LblScaleBaud.Text = L["ScaleBaud"];
        LblLabelPrinter.Text = L["LabelPrinter"];
        ScaleHintText.Text = L["ScaleHint"];
        LblUsername.Text = L["Username"];
        LblPassword.Text = L["Password"];
        TestServerButton.Content = L["CheckUrl"];
        LoginButton.Content = L["Login"];
        LogoutButton.Content = L["Logout"];
        SaveSettingsButton.Content = L["SaveSettings"];
        ServerHintText.Text = L["ServerHint"];
        ClaimsPendingText.Text = L["ClaimsPending"];
        NoWarehousesHint.Text = L["NoWarehouses"];
        LblWhName.Text = L["WarehouseName"];
        LblWhRows.Text = L["Rows"];
        LblWhCols.Text = L["Columns"];
        WhName.ToolTip = L["WarehouseName"];
        WhRows.ToolTip = L["Rows"];
        WhCols.ToolTip = L["Columns"];
        CreateWhButton.Content = L["CreateWarehouse"];
        AppCatalogButton.Content = L["AppCatalog"];
        RefreshWhButton.Content = L["Refresh"];
        RefreshUsersButton.Content = L["Refresh"];
        RefreshCurrentButton.Content = L["Refresh"];
        RefreshHistoryButton.Content = L["Refresh"];
        UsersHintText.Text = L["UsersHint"];
        HistoryFilter.ToolTip = L["FilterBin"];
        LblHistoryFilter.Text = L["FilterBin"];
        LblRegistrosFilter.Text = L["RegistrosFilter"];
        LblRegistrosKind.Text = L["RegistrosKind"];
        KpiParkedLabel.Text = L["KpiParked"];
        KpiFillLabel.Text = L["KpiFill"];
        KpiFreeLabel.Text = L["KpiFree"];
        KpiModelsLabel.Text = L["KpiModels"];
        ChartStockByModelTitle.Text = L["ChartStockByModel"];
        ParkFormHint.Text = L["ParkFormHint"];
        ParkButton.Content = L["Park"];
        ScanButton.Content = L["Scan"];
        UnparkButton.Content = L["Unpark"];
        LabelsHintText.Text = L["LabelsHint"];
        LblLabelMode.Text = L["LabelMode"];
        LblLabelGlobalStyle.Text = L["LabelGlobalStyle"];
        LblLabelOrientation.Text = L["LabelOrientation"];
        RefreshLabelModeItems(selectGlobal: IsGlobalLabelMode);
        LblLabelCode.Text = L["LabelCode"];
        LblLabelFormat.Text = L["LabelFormat"];
        LblLabelMedia.Text = L["LabelMedia"];
        LblLabelCopies.Text = L["LabelCopies"];
        LblLabelCustomW.Text = L["LabelCustomW"];
        LblLabelCustomH.Text = L["LabelCustomH"];
        LblLabelTitle.Text = L["LabelTitle"];
        LblLabelLot.Text = L["LabelLot"];
        LblLabelExpiry.Text = L["LabelExpiry"];
        LblLabelCommodity.Text = L["LabelCommodity"];
        LblLabelOrigin.Text = L["LabelOrigin"];
        LblLabelBarcodes.Text = L["LabelBarcodes"];
        LblLabelPreview.Text = L["LabelPreview"];
        LabelScanButton.Content = L["LabelScan"];
        LabelPreviewButton.Content = L["LabelPreviewBtn"];
        LabelPrintButton.Content = L["LabelPrint"];
        LblParkWarehouse.Text = L["ParkWarehouse"];
        LblParkModel.Text = L["ParkModel"];
        LblParkBin.Text = L["ParkBin"];
        LblParkColor.Text = L["ParkColor"];
        LblParkQty.Text = L["ParkQty"];
        LblMoveRow.Text = L["MoveRow"];
        LblMovePos.Text = L["MovePos"];
        LblParkRow.Text = L["ParkRow"];
        LblParkPos.Text = L["ParkPos"];
        LblParkLot.Text = L["LabelLot"];
        CreateLotButton.Content = L["CreateLot"];
        LblParkNotes.Text = L["ParkNotes"];
        ParkWarehouseBox.ToolTip = L["ParkWarehouse"];
        ParkModelBox.ToolTip = L["ParkModel"];
        ParkBinBox.ToolTip = L["ParkBin"];
        ParkColorBox.ToolTip = L["ParkColor"];
        ParkRowBox.ToolTip = L["ParkRow"];
        ParkPosBox.ToolTip = L["ParkPos"];
        ParkNotesBox.ToolTip = L["ParkNotes"];
        EmptyCurrentHint.Text = L["EmptyCurrent"];
        EmptyHistoryHint.Text = L["EmptyHistory"];
        EmptyRegistrosHint.Text = L["EmptyRegistros"];
        EmptyUsersHint.Text = L["EmptyUsers"];
        RegistrosHintText.Text = L["RegistrosHint"];
        RegistrosAuditLimitedText.Text = L["RegistrosAuditLimited"];
        RegistrosFilter.ToolTip = L["RegistrosFilter"];
        RegistrosKindBox.ToolTip = L["RegistrosKind"];
        RefreshRegistrosButton.Content = L["Refresh"];
        ExportRegistrosCsvButton.Content = L["ExportCsv"];
        ExportRegistrosJsonButton.Content = L["ExportJson"];
        ApplyGridHeaders(L);
        FillRegistrosKinds(L);
        UpdatePageTitle();
        UpdateSessionStatus();
        UpdateEmptyHints();
    }

    private void UpdateWindowTitle()
    {
        var brand = _rt.Brand;
        Title = _rt.Client.IsAuthenticated && !string.IsNullOrWhiteSpace(_rt.Client.DisplayName)
            ? $"{brand.ProductName} · {_rt.Client.DisplayName}"
            : brand.AppTitle;
    }

    private void ApplyGridHeaders(Loc L)
    {
        SetHeaders(WarehousesGrid, L["ColCode"], L["ColName"], L["ColRows"], L["ColColumns"], L["ColGrid"], L["ColSite"]);
        SetHeaders(CurrentGrid, L["ColWarehouse"], L["ColModel"], L["ColBin"], L["ColColor"], L["ColQty"], L["ColLot"], L["ColHeld"], L["ColRow"], L["ColPos"], L["ColUser"], L["ColTime"], L["ColGps"]);
        SetHeaders(HistoryGrid, L["ColWarehouse"], L["ColModel"], L["ColBin"], L["ColColor"], L["ColQty"], L["ColLot"], L["ColRow"], L["ColPos"], L["ColUser"], L["ColTime"], L["ColGps"]);
        SetHeaders(RegistrosGrid, L["ColTime"], L["ColUser"], L["ColKind"], L["ColDetail"], L["ColWarehouse"], L["ColBin"], L["ColSource"]);
        SetHeaders(UsersGrid, L["ColUsername"], L["ColDisplayName"], L["ColRoles"], L["ColActive"]);
    }

    private static void SetHeaders(DataGrid grid, params string[] headers)
    {
        for (var i = 0; i < headers.Length && i < grid.Columns.Count; i++)
            grid.Columns[i].Header = headers[i];
    }

    private void FillRegistrosKinds(Loc L)
    {
        var selected = (RegistrosKindBox.SelectedItem as ComboBoxItem)?.Tag as string;
        RegistrosKindBox.Items.Clear();
        void Add(string tag, string label) =>
            RegistrosKindBox.Items.Add(new ComboBoxItem { Content = label, Tag = tag });
        Add("all", L["KindAll"]);
        Add("park", L["KindPark"]);
        Add("unpark", L["KindUnpark"]);
        Add("login", L["KindLogin"]);
        Add("logout", L["KindLogout"]);
        Add("warehouse", L["KindWarehouse"]);
        Add("material", L["KindMaterial"]);
        Add("location", L["KindLocation"]);
        RegistrosKindBox.SelectedIndex = 0;
        if (!string.IsNullOrWhiteSpace(selected))
        {
            for (var i = 0; i < RegistrosKindBox.Items.Count; i++)
            {
                if (RegistrosKindBox.Items[i] is ComboBoxItem c
                    && string.Equals(c.Tag as string, selected, StringComparison.OrdinalIgnoreCase))
                {
                    RegistrosKindBox.SelectedIndex = i;
                    break;
                }
            }
        }
    }

    private void UpdatePageTitle()
    {
        var L = Loc.Instance;
        string helpKey;
        if (NavBrand.IsChecked == true)
        {
            PageTitle.Text = L["NavBrand"];
            helpKey = HelpTexts.Keys.Brand;
        }
        else if (NavWarehouses.IsChecked == true)
        {
            PageTitle.Text = L["NavWarehouses"];
            helpKey = HelpTexts.Keys.Warehouses;
        }
        else if (NavCurrent.IsChecked == true)
        {
            PageTitle.Text = L["NavCurrent"];
            helpKey = HelpTexts.Keys.Current;
        }
        else if (NavLabels.IsChecked == true)
        {
            PageTitle.Text = L["NavLabels"];
            helpKey = HelpTexts.Keys.Labels;
        }
        else if (NavMap.IsChecked == true)
        {
            PageTitle.Text = L["NavMap"];
            helpKey = HelpTexts.Keys.Map;
        }
        else if (NavHistory.IsChecked == true)
        {
            PageTitle.Text = L["NavHistory"];
            helpKey = HelpTexts.Keys.History;
        }
        else if (NavRegistros.IsChecked == true)
        {
            PageTitle.Text = L["NavRegistros"];
            helpKey = HelpTexts.Keys.Registros;
        }
        else if (NavUsers.IsChecked == true)
        {
            PageTitle.Text = L["NavUsers"];
            helpKey = HelpTexts.Keys.Users;
        }
        else if (NavProfile.IsChecked == true)
        {
            PageTitle.Text = "Tipo de producto";
            helpKey = HelpTexts.Keys.Connection;
        }
        else if (NavSector.IsChecked == true)
        {
            PageTitle.Text = "Ficha y frío";
            helpKey = HelpTexts.Keys.Current;
        }
        else
        {
            PageTitle.Text = L["NavConnection"];
            helpKey = HelpTexts.Keys.Connection;
        }

        InfoHelpUi.SetTitleHelpKey(helpKey);
    }

    private void WireInfoHelp()
    {
        if (_helpWired)
            return;
        _helpWired = true;

        InfoHelpUi.AttachToTitle(PageTitle, HelpTexts.Keys.Connection, this);

        InfoHelpUi.AttachBeside(LblServerUrl, HelpTexts.Keys.ServerUrl, this);
        InfoHelpUi.AttachBeside(LblWhName, HelpTexts.Keys.WarehouseCreate, this);
        InfoHelpUi.AttachBeside(LblWhRows, HelpTexts.Keys.WarehouseCreate, this);
        InfoHelpUi.AttachBeside(LblWhCols, HelpTexts.Keys.WarehouseCreate, this);

        InfoHelpUi.AttachBeside(LblParkBin, HelpTexts.Keys.Ean13, this);
        InfoHelpUi.AttachBeside(LblParkColor, HelpTexts.Keys.Dun14, this);
        InfoHelpUi.AttachBeside(LblParkQty, HelpTexts.Keys.Quantity, this);
        InfoHelpUi.AttachBeside(LblParkModel, HelpTexts.Keys.Description, this);
        InfoHelpUi.AttachBeside(LblParkRow, HelpTexts.Keys.Slot, this);
        InfoHelpUi.AttachBeside(LblParkPos, HelpTexts.Keys.Slot, this);
        InfoHelpUi.AttachBeside(LblMoveRow, HelpTexts.Keys.MoveTo, this);
        InfoHelpUi.AttachBeside(LblMovePos, HelpTexts.Keys.MoveTo, this);
        InfoHelpUi.AttachBeside(LblParkNotes, HelpTexts.Keys.Notes, this);
        InfoHelpUi.AttachBeside(LblParkWarehouse, HelpTexts.Keys.Current, this);

        InfoHelpUi.AttachAfter(ParkButton, HelpTexts.Keys.Park, this);
        InfoHelpUi.AttachAfter(ScanButton, HelpTexts.Keys.Scan, this);
        InfoHelpUi.AttachAfter(UnparkButton, HelpTexts.Keys.Unpark, this);

        InfoHelpUi.AttachBeside(LblLabelMode, HelpTexts.Keys.LabelGlobal, this);
        InfoHelpUi.AttachBeside(LblLabelCode, HelpTexts.Keys.LabelCode, this);
        InfoHelpUi.AttachBeside(LblLabelFormat, HelpTexts.Keys.LabelFormat, this);
        InfoHelpUi.AttachBeside(LblLabelMedia, HelpTexts.Keys.LabelMedia, this);
        InfoHelpUi.AttachAfter(LabelPrintButton, HelpTexts.Keys.LabelPrint, this);

        UpdatePageTitle();
    }

    private void LangButton_Click(object sender, RoutedEventArgs e)
    {
        Loc.Instance.Language = Loc.Instance.IsChinese ? "es" : "zh";
        _rt.Settings.Language = Loc.Instance.Language;
        _rt.Settings.Save();
        ApplyLanguage();
        _ = RefreshDataAsync();
    }

    private void Nav_Checked(object sender, RoutedEventArgs e)
    {
        if (!IsLoaded) return;
        if (!_rt.Client.IsAuthenticated
            && sender is FrameworkElement fe
            && !ReferenceEquals(fe, NavConnection)
            && !ReferenceEquals(fe, NavProfile))
        {
            NavConnection.IsChecked = true;
            ShowPanel(PanelConnection);
            UpdatePageTitle();
            return;
        }

        if (NavBrand.IsChecked == true && !_rt.Client.CanManageBrand)
        {
            NavConnection.IsChecked = true;
            ShowPanel(PanelConnection);
            UpdatePageTitle();
            return;
        }

        if (NavBrand.IsChecked == true) ShowPanel(PanelBrand);
        else if (NavWarehouses.IsChecked == true) ShowPanel(PanelWarehouses);
        else if (NavCurrent.IsChecked == true) ShowPanel(PanelCurrent);
        else if (NavLabels.IsChecked == true) ShowPanel(PanelLabels);
        else if (NavMap.IsChecked == true) ShowPanel(PanelMap);
        else if (NavHistory.IsChecked == true) ShowPanel(PanelHistory);
        else if (NavRegistros.IsChecked == true) ShowPanel(PanelRegistros);
        else if (NavUsers.IsChecked == true) ShowPanel(PanelUsers);
        else if (NavProfile.IsChecked == true) ShowPanel(PanelProfile);
        else if (NavSector.IsChecked == true) ShowPanel(PanelSector);
        else ShowPanel(PanelConnection);
        UpdatePageTitle();
        if (NavBrand.IsChecked == true)
            LoadBrandEditorFields();
        else
            _ = RefreshDataAsync();
        if (NavMap.IsChecked == true)
            ReloadMapFromSelection();
        if (NavSector.IsChecked == true)
            _ = LoadSectorAsync();
        if (NavProfile.IsChecked == true)
            ProfileCurrentText.Text = string.IsNullOrWhiteSpace(_rt.Settings.ProductProfile)
                ? "Aún no hay tipo elegido."
                : "Tipo actual: " + _rt.Settings.ProductProfile;
    }

    private void ShowPanel(UIElement panel)
    {
        PanelConnection.Visibility = Visibility.Collapsed;
        PanelBrand.Visibility = Visibility.Collapsed;
        PanelWarehouses.Visibility = Visibility.Collapsed;
        PanelCurrent.Visibility = Visibility.Collapsed;
        PanelLabels.Visibility = Visibility.Collapsed;
        PanelMap.Visibility = Visibility.Collapsed;
        PanelHistory.Visibility = Visibility.Collapsed;
        PanelRegistros.Visibility = Visibility.Collapsed;
        PanelUsers.Visibility = Visibility.Collapsed;
        PanelProfile.Visibility = Visibility.Collapsed;
        PanelSector.Visibility = Visibility.Collapsed;
        panel.Visibility = Visibility.Visible;
    }

    private bool EnsureCanManageBrand()
    {
        if (_rt.Client.CanManageBrand) return true;
        MessageBox.Show(Loc.Instance["NeedPermission"], Title);
        return false;
    }

    private void BrandPickLogo_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureCanManageBrand()) return;
        var dlg = new Microsoft.Win32.OpenFileDialog
        {
            Filter = "Image|*.png;*.jpg;*.jpeg;*.webp;*.bmp;*.gif|PNG|*.png|JPEG|*.jpg;*.jpeg",
        };
        if (dlg.ShowDialog() != true) return;
        _pendingLogoPath = dlg.FileName;
        SetLogoImage(BrandPreviewImage, _pendingLogoPath);
    }

    private void BrandClearLogo_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureCanManageBrand()) return;
        _pendingLogoPath = null;
        try { _rt.ClearBrandLogo(); } catch { /* ignore */ }
        ApplyBrandToChrome();
        ShowStatusOk(Loc.Instance["BrandSaved"]);
    }

    private void BrandSave_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureCanManageBrand()) return;
        var profile = new BrandProfile
        {
            ProductName = BrandProductBox.Text ?? "",
            BrandDisplay = BrandDisplayBox.Text ?? "",
            AppTitle = BrandAppTitleBox.Text ?? "",
            Tagline = BrandTaglineBox.Text ?? "",
            Accent = BrandAccentBox.Text ?? "",
            AccentDeep = BrandAccentDeepBox.Text ?? "",
            LogoFileName = _rt.Brand.LogoFileName,
        };
        try
        {
            _rt.SaveBrand(profile, _pendingLogoPath);
            _pendingLogoPath = null;
            ApplyBrandToChrome();
            ShowStatusOk(Loc.Instance["BrandSaved"]);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
    }

    private void BrandReset_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureCanManageBrand()) return;
        var confirm = MessageBox.Show(
            Loc.Instance["BrandResetConfirm"],
            Loc.Instance["Confirm"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
            return;
        _pendingLogoPath = null;
        var defaults = BrandStore.CreateDefault();
        try
        {
            _rt.SaveBrand(defaults);
            try { _rt.ClearBrandLogo(); } catch { /* ignore */ }
            _rt.SaveBrand(BrandStore.CreateDefault());
            ApplyBrandToChrome();
            ShowStatusOk(Loc.Instance["BrandSaved"]);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
    }

    private void BrandOpenFolder_Click(object sender, RoutedEventArgs e)
    {
        if (!EnsureCanManageBrand()) return;
        try
        {
            Directory.CreateDirectory(_rt.BrandWriteDirectory);
            Process.Start(new ProcessStartInfo
            {
                FileName = _rt.BrandWriteDirectory,
                UseShellExecute = true,
            });
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
    }

    private void SaveSettingsFromUi(bool persist)
    {
        _rt.Settings.ServerUrl = ServerUrlBox.Text.Trim().TrimEnd('/');
        _rt.Settings.Username = UsernameBox.Text.Trim();
        _rt.Settings.ScalePort = (ScalePortBox.Text ?? "").Trim();
        _rt.Settings.ScaleBaud = int.TryParse(ScaleBaudBox.Text, out var baud) ? baud : 9600;
        _rt.Settings.LabelPrinter = (LabelPrinterBox.Text ?? "").Trim();
        if (persist) _rt.Settings.Save();
        ApplyScalePort();
    }

    private void ApplyScalePort()
    {
        try
        {
            _scale.Open(_rt.Settings.ScalePort, _rt.Settings.ScaleBaud);
        }
        catch (Exception ex)
        {
            ShowStatusError(ex.Message);
        }
    }

    private void AcceptScaleLine(string line)
    {
        if (PanelLabels.Visibility == Visibility.Visible)
        {
            LabelCodeBox.Text = line;
            LabelScan_Click(this, new RoutedEventArgs());
            return;
        }

        ParkBinBox.Text = line;
        Scan_Click(this, new RoutedEventArgs());
    }

    private void UpdateSessionStatus()
    {
        var L = Loc.Instance;
        UpdateWindowTitle();

        if (_rt.Client.IsAuthenticated)
        {
            var roles = _rt.Client.Roles;
            var rolesSummary = roles.Count > 0
                ? string.Join(", ", roles.Take(4)) + (roles.Count > 4 ? "…" : "")
                : "—";
            var sessionLine = _busy
                ? $"{L["LoggedIn"]}: {_rt.Client.DisplayName} · {L["Busy"]}"
                : $"{L["LoggedIn"]}: {_rt.Client.DisplayName}";
            ApiStatusText.Text = sessionLine;
            ApiStatusText.Foreground = (Brush)FindResource("OnlineBrush");

            SessionBanner.Visibility = Visibility.Visible;
            SessionBannerUser.Text = $"{_rt.Client.DisplayName} ({_rt.Client.UserName})";
            SessionBannerRoles.Text = $"{L["SessionRoles"]}: {rolesSummary}";

            SidebarSessionChip.Visibility = Visibility.Visible;
            SidebarSessionUser.Text = _rt.Client.DisplayName;
            SidebarSessionRoles.Text = rolesSummary;
        }
        else
        {
            ApiStatusText.Text = L["LoggedOut"];
            ApiStatusText.Foreground = (Brush)FindResource("OfflineBrush");
            SessionBanner.Visibility = Visibility.Collapsed;
            SessionBannerUser.Text = "";
            SessionBannerRoles.Text = "";
            SidebarSessionChip.Visibility = Visibility.Collapsed;
            SidebarSessionUser.Text = "";
            SidebarSessionRoles.Text = "";
        }

        ClaimsPendingText.Visibility =
            _rt.Client.IsAuthenticated && !_rt.Client.ClaimsKnown
                ? Visibility.Visible
                : Visibility.Collapsed;

        ApplyAuthNavVisibility();
        ApplyPermissionGates();
    }

    private void ApplyAuthNavVisibility()
    {
        var loggedIn = _rt.Client.IsAuthenticated;
        var vis = loggedIn ? Visibility.Visible : Visibility.Collapsed;
        NavWarehouses.Visibility = vis;
        NavCurrent.Visibility = vis;
        NavLabels.Visibility = vis;
        NavMap.Visibility = vis;
        NavHistory.Visibility = vis;
        NavRegistros.Visibility = vis;
        NavUsers.Visibility = vis;
        NavBrand.Visibility = loggedIn && _rt.Client.CanManageBrand
            ? Visibility.Visible
            : Visibility.Collapsed;
        NavConnection.Visibility = Visibility.Visible;

        if (!loggedIn)
        {
            if (NavConnection.IsChecked != true)
                NavConnection.IsChecked = true;
            ShowPanel(PanelConnection);
            UpdatePageTitle();
            return;
        }

        if (NavBrand.IsChecked == true && !_rt.Client.CanManageBrand)
        {
            NavConnection.IsChecked = true;
            ShowPanel(PanelConnection);
            UpdatePageTitle();
        }
    }

    private void ApplyPermissionGates()
    {
        var L = Loc.Instance;
        var auth = _rt.Client.IsAuthenticated && !_busy;
        var claimsReady = auth && _rt.Client.ClaimsKnown;
        var canWh = claimsReady && _rt.Client.CanManageWarehouse;
        var canPark = claimsReady && _rt.Client.CanPark;
        var canReadStock = claimsReady && _rt.Client.CanReadStock;
        var canAudit = claimsReady && _rt.Client.CanVerifyAudit;
        var canUsers = claimsReady && _rt.Client.CanReadUsers;
        var canCatalog = claimsReady && _rt.Client.IsAdminOrGerente;
        var canChat = claimsReady && _rt.Client.CanChatRead;

        var canBrand = claimsReady && _rt.Client.CanManageBrand;

        ChatButton.IsEnabled = canChat && !_busy;
        ChatButton.Visibility = canChat ? Visibility.Visible : Visibility.Collapsed;
        UpdateChatBadge();
        var canInv = claimsReady && (_rt.Client.CanReadStock || _rt.Client.CanAdjustStock || _rt.Client.CanCountStock || _rt.Client.CanManageMaterial);
        InventoryToolsButton.IsEnabled = canInv && !_busy;
        InventoryToolsButton.Visibility = canInv ? Visibility.Visible : Visibility.Collapsed;
        CreateWhButton.IsEnabled = canWh && !_busy;
        ParkButton.IsEnabled = canPark && !_busy;
        UnparkButton.IsEnabled = canPark && !_busy;
        ScanButton.IsEnabled = !_busy;
        ExportRegistrosCsvButton.IsEnabled = canAudit && !_busy;
        ExportRegistrosJsonButton.IsEnabled = canAudit && !_busy;
        RefreshUsersButton.IsEnabled = canUsers && !_busy;
        RefreshWhButton.IsEnabled = canReadStock && !_busy;
        RefreshCurrentButton.IsEnabled = canReadStock && !_busy;
        RefreshHistoryButton.IsEnabled = canReadStock && !_busy;
        RefreshRegistrosButton.IsEnabled = canReadStock && !_busy;
        AppCatalogButton.IsEnabled = canCatalog && !_busy;
        AppCatalogButton.Visibility = canCatalog ? Visibility.Visible : Visibility.Collapsed;
        BrandPickLogoButton.IsEnabled = canBrand && !_busy;
        BrandClearLogoButton.IsEnabled = canBrand && !_busy;
        BrandSaveButton.IsEnabled = canBrand && !_busy;
        BrandResetButton.IsEnabled = canBrand && !_busy;
        BrandOpenFolderButton.IsEnabled = canBrand && !_busy;
        LabelScanButton.IsEnabled = !_busy;
        LabelPreviewButton.IsEnabled = !_busy;
        LabelPrintButton.IsEnabled = !_busy;
        BrandProductBox.IsEnabled = canBrand;
        BrandDisplayBox.IsEnabled = canBrand;
        BrandAppTitleBox.IsEnabled = canBrand;
        BrandTaglineBox.IsEnabled = canBrand;
        BrandAccentBox.IsEnabled = canBrand;
        BrandAccentDeepBox.IsEnabled = canBrand;

        ParkModelBox.IsEnabled = !_busy;
        ParkBinBox.IsEnabled = !_busy;
        ParkColorBox.IsEnabled = !_busy;
        ParkQtyBox.IsEnabled = !_busy;
        ParkRowBox.IsEnabled = !_busy;
        ParkPosBox.IsEnabled = !_busy;
        ParkNotesBox.IsEnabled = !_busy;
        ParkWarehouseBox.IsEnabled = !_busy;
        MapModeView.IsEnabled = !_busy;
        MapModePaint.IsEnabled = !_busy;
        MapModeErase.IsEnabled = !_busy;
        MapAddZoneButton.IsEnabled = !_busy;
        MapZoneNameBox.IsEnabled = !_busy;
        MapZoneColorBox.IsEnabled = !_busy;

        CreateWhButton.ToolTip = canWh ? null : L["NeedPermission"];
        ParkButton.ToolTip = canPark ? L["Park"] : L["NeedPermission"];
        UnparkButton.ToolTip = canPark ? L["Unpark"] : L["NeedPermission"];
        ExportRegistrosCsvButton.ToolTip = canAudit ? L["ExportCsv"] : L["NeedPermission"];
        ExportRegistrosJsonButton.ToolTip = canAudit ? L["ExportJson"] : L["NeedPermission"];
        RefreshUsersButton.ToolTip = canUsers ? L["Refresh"] : L["NeedPermission"];
        RefreshWhButton.ToolTip = canReadStock ? L["Refresh"] : L["NeedPermission"];
        RefreshCurrentButton.ToolTip = canReadStock ? L["Refresh"] : L["NeedPermission"];
        RefreshHistoryButton.ToolTip = canReadStock ? L["Refresh"] : L["NeedPermission"];
        RefreshRegistrosButton.ToolTip = canReadStock ? L["Refresh"] : L["NeedPermission"];

        var missing = new List<string>();
        if (claimsReady)
        {
            if (!_rt.Client.CanReadStock) missing.Add(L["PermStockRead"]);
            if (!_rt.Client.CanManageWarehouse) missing.Add(L["PermWarehouse"]);
            if (!_rt.Client.CanPark) missing.Add(L["PermStock"]);
            if (!_rt.Client.CanManageMaterial) missing.Add(L["PermMaterial"]);
            if (!_rt.Client.CanVerifyAudit) missing.Add(L["PermAudit"]);
            if (!_rt.Client.CanReadUsers) missing.Add(L["PermUsers"]);
        }

        var hint = missing.Count > 0
            ? $"{L["NeedPermission"]}: {string.Join(" · ", missing)}"
            : null;

        if (hint is not null)
        {
            PermissionHintText.Visibility = Visibility.Visible;
            PermissionHintText.Text = hint;
            PermissionHintText.ToolTip = L["PermissionDeniedHint"];
            HeaderPermissionHint.Visibility = Visibility.Visible;
            HeaderPermissionHint.Text = hint;
            HeaderPermissionHint.ToolTip = L["PermissionDeniedHint"];
        }
        else
        {
            PermissionHintText.Visibility = Visibility.Collapsed;
            PermissionHintText.ToolTip = null;
            HeaderPermissionHint.Visibility = Visibility.Collapsed;
            HeaderPermissionHint.ToolTip = null;
        }
    }

    private void ShowStatusOk(string message) => ShowActionStatus(message, ok: true);

    private void ShowStatusError(string message) => ShowActionStatus(message, ok: false);

    private void ShowActionStatus(string message, bool ok)
    {
        ActionStatusText.Text = message;
        ActionStatusText.Foreground = (Brush)FindResource(ok ? "OnlineBrush" : "AccentDeepBrush");
        ActionStatusText.Visibility = Visibility.Visible;

        _actionToastTimer ??= new DispatcherTimer { Interval = TimeSpan.FromSeconds(4) };
        _actionToastTimer.Stop();
        _actionToastTimer.Tick -= ActionToast_Tick;
        _actionToastTimer.Tick += ActionToast_Tick;
        _actionToastTimer.Start();
    }

    private void ActionToast_Tick(object? sender, EventArgs e)
    {
        _actionToastTimer?.Stop();
        ActionStatusText.Visibility = Visibility.Collapsed;
        ActionStatusText.Text = "";
    }

    private void SetBusy(bool busy)
    {
        _busy = busy;
        TestServerButton.IsEnabled = !busy;
        LoginButton.IsEnabled = !busy;
        LogoutButton.IsEnabled = !busy;
        SaveSettingsButton.IsEnabled = !busy;
        MapExportButton.IsEnabled = !busy;
        MapImportButton.IsEnabled = !busy;
        MapRefreshButton.IsEnabled = !busy;
        if (!busy)
        {
            ApplyPermissionGates();
            UpdateSessionStatus();
            return;
        }

        RefreshWhButton.IsEnabled = false;
        RefreshCurrentButton.IsEnabled = false;
        RefreshHistoryButton.IsEnabled = false;
        RefreshRegistrosButton.IsEnabled = false;
        CreateWhButton.IsEnabled = false;
        ParkButton.IsEnabled = false;
        UnparkButton.IsEnabled = false;
        ScanButton.IsEnabled = false;
        ExportRegistrosCsvButton.IsEnabled = false;
        ExportRegistrosJsonButton.IsEnabled = false;
        InventoryToolsButton.IsEnabled = false;
        AppCatalogButton.IsEnabled = false;
        BrandPickLogoButton.IsEnabled = false;
        BrandClearLogoButton.IsEnabled = false;
        BrandSaveButton.IsEnabled = false;
        BrandResetButton.IsEnabled = false;
        LabelScanButton.IsEnabled = false;
        LabelPreviewButton.IsEnabled = false;
        LabelPrintButton.IsEnabled = false;
        UpdateSessionStatus();
    }

    private bool TryBeginBusy()
    {
        if (_busy) return false;
        SetBusy(true);
        return true;
    }

    private void PasswordBox_KeyDown(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter)
        {
            e.Handled = true;
            Login_Click(sender, e);
        }
    }

    private async void TestServer_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBeginBusy()) return;
        try
        {
            SaveSettingsFromUi(true);
            _rt.Client.Configure(_rt.Settings.ServerUrl);
            var ok = await _rt.Client.PingAsync();
            if (ok) ShowStatusOk(Loc.Instance["Connected"]);
            else ShowStatusError(Loc.Instance["Error"]);
        }
        catch (Exception ex)
        {
            ShowStatusError(Loc.Instance.FormatError(ex));
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void Login_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBeginBusy()) return;
        try
        {
            SaveSettingsFromUi(false);
            _rt.Client.Configure(_rt.Settings.ServerUrl);
            var user = UsernameBox.Text.Trim();
            var pass = PasswordBox.Password;
            if (user.Length < 1 || pass.Length < 1)
            {
                MessageBox.Show(Loc.Instance["NeedLogin"], Title);
                return;
            }

            await _rt.Client.LoginAsync(user, pass);
            try { _rt.PersistSession(); }
            catch (Exception ex)
            {
                ShowStatusError(Loc.Instance.FormatError(ex));
            }
            PasswordBox.Password = "";
            UpdateSessionStatus();
            ShowStatusOk(Loc.Instance["Connected"]);
            await StartChatSessionAsync();
            await RefreshDataAsync(force: true);
        }
        catch (Exception ex)
        {
            ShowStatusError(Loc.Instance.FormatError(ex));
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void InventoryTools_Click(object sender, RoutedEventArgs e)
    {
        if (!_rt.Client.IsAuthenticated)
        {
            ShowStatusError(Loc.Instance["NeedLogin"]);
            return;
        }

        InventoryToolsDialog.Show(this, _rt.Client, _rt.Catalog, _rt.Mapper);
    }

    private void Chat_Click(object sender, RoutedEventArgs e)
    {
        if (!_rt.Client.IsAuthenticated || !_rt.Client.CanChatRead)
        {
            ShowStatusError("Sin permiso de chat (Chat.Read).");
            return;
        }

        _chatUnread = 0;
        UpdateChatBadge();
        if (_openChat is { IsLoaded: true })
        {
            _openChat.Activate();
            return;
        }

        _openChat = new ChatWindow(_rt.Client, _rt.ChatHub) { Owner = this };
        _openChat.Closed += (_, _) =>
        {
            _openChat = null;
            _ = RefreshChatUnreadFromServerAsync();
        };
        _openChat.Show();
    }

    private async void Logout_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        var confirm = MessageBox.Show(
            Loc.Instance["LogoutConfirm"],
            Loc.Instance["Confirm"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
            return;
        if (!TryBeginBusy()) return;
        try
        {
            try { await _rt.Client.LogoutServerAsync(); } catch { /* ignore */ }
            await StopChatSessionAsync();
            _rt.Client.ClearSession();
            _rt.Settings.ClearSession();
            _rt.Settings.Save();
            _warehouses.Clear();
            _users.Clear();
            _current.Clear();
            _history.Clear();
            _registros.Clear();
            UpdateEmptyHints();
            UpdateSessionStatus();
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task StartChatSessionAsync()
    {
        if (!_rt.Client.CanChatRead) return;
        try
        {
            await _rt.ChatHub.StartSessionAsync();
            await RefreshChatUnreadFromServerAsync();
            if (!_rt.ChatHub.IsConnected)
            {
                var detail = string.IsNullOrWhiteSpace(_rt.ChatHub.LastError)
                    ? "historial REST disponible"
                    : _rt.ChatHub.LastError;
                ShowActionStatus($"Chat hub no conectado ({detail}).", ok: false);
            }
        }
        catch (Exception ex)
        {
            ShowActionStatus($"Chat hub: {ex.Message}. Historial REST disponible.", ok: false);
        }
    }

    private async Task StopChatSessionAsync()
    {
        _chatUnread = 0;
        UpdateChatBadge();
        try { await _rt.ChatHub.DisconnectAsync(); } catch { /* ignore */ }
    }

    private async Task RefreshChatUnreadFromServerAsync()
    {
        if (!_rt.Client.IsAuthenticated || !_rt.Client.CanChatRead) return;
        try
        {
            var channels = await _rt.Client.GetChatChannelsAsync();
            _chatUnread = channels.Sum(c => Math.Max(0, c.UnreadCount));
            UpdateChatBadge();
        }
        catch
        {
            /* badge best-effort */
        }
    }

    private void OnSessionChatMessage(Shared.Dtos.ChatMessageDto message)
    {
        if (message.AuthorUserId == _rt.Client.UserId) return;
        Dispatcher.Invoke(() =>
        {
            var chatOpen = _openChat is { IsLoaded: true, IsVisible: true };
            if (!chatOpen)
            {
                _chatUnread++;
                UpdateChatBadge();
                ChatToast.Show($"Chat: {message.AuthorUserName}", message.Body);
            }
        });
    }

    private void UpdateChatBadge()
    {
        if (ChatButton is null) return;
        ChatButton.Content = _chatUnread > 0 ? $"Chat ({_chatUnread})" : "Chat";
    }

    private void SaveSettings_Click(object sender, RoutedEventArgs e)
    {
        SaveSettingsFromUi(true);
        try { _rt.Client.Configure(_rt.Settings.ServerUrl); } catch { /* ignore */ }
        ShowStatusOk(Loc.Instance["SettingsSaved"]);
    }

    private async void AppCatalog_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !_rt.Client.IsAuthenticated || !_rt.Client.IsAdminOrGerente)
            return;

        try
        {
            if (await AppCatalogDialog.ShowAsync(this, _rt.Client, _rt.Catalog, "Almacen") == true)
            {
                ShowActionStatus(Loc.Instance["AppCatalogSaved"], ok: true);
                await RefreshDataAsync(force: true);
            }
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
    }

    private async void CreateWarehouse_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (!_rt.Client.IsAuthenticated)
        {
            MessageBox.Show(Loc.Instance["NeedLogin"], Title);
            return;
        }
        if (!_rt.Client.CanManageWarehouse)
        {
            MessageBox.Show(Loc.Instance["NeedPermission"], Title);
            return;
        }

        var name = WhName.Text.Trim();
        if (name.Length < 1 || !int.TryParse(WhRows.Text, out var rows) || !int.TryParse(WhCols.Text, out var cols) || rows < 1 || cols < 1)
        {
            MessageBox.Show(Loc.Instance["InvalidWarehouse"], Title);
            return;
        }

        var confirm = MessageBox.Show(
            string.Format(Loc.Instance["CreateWhConfirm"], name, rows, cols),
            Loc.Instance["Confirm"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
            return;

        if (!TryBeginBusy()) return;
        try
        {
            await _rt.Mapper.CreateWarehouseAsync(new CreateWarehouseRequest
            {
                Name = name,
                Rows = rows,
                Columns = cols,
            });
            WhName.Text = "";
            WhRows.Text = "";
            WhCols.Text = "";
            ShowStatusOk(Loc.Instance["CreateWhOk"]);
            await RefreshDataAsync(force: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void RefreshAll_Click(object sender, RoutedEventArgs e) => await RefreshDataAsync();

    private async void ExportRegistrosCsv_Click(object sender, RoutedEventArgs e) =>
        await ExportRegistrosAsync("csv");

    private async void ExportRegistrosJson_Click(object sender, RoutedEventArgs e) =>
        await ExportRegistrosAsync("json");

    private async Task ExportRegistrosAsync(string format)
    {
        if (_busy) return;
        if (!_rt.Client.IsAuthenticated)
        {
            MessageBox.Show(Loc.Instance["NeedLogin"], Title);
            return;
        }
        if (!_rt.Client.CanVerifyAudit)
        {
            MessageBox.Show(Loc.Instance["NeedPermission"], Title);
            return;
        }

        if (!TryBeginBusy()) return;
        try
        {
            var (bytes, fileName, _) = await _rt.Client.ExportAuditEntriesAsync(format);
            var dialog = new Microsoft.Win32.SaveFileDialog
            {
                FileName = fileName,
                Filter = format == "json"
                    ? "JSON (*.json)|*.json|All|*.*"
                    : "CSV (*.csv)|*.csv|All|*.*",
            };
            if (dialog.ShowDialog() != true)
                return;
            await System.IO.File.WriteAllBytesAsync(dialog.FileName, bytes);
            ShowStatusOk(Loc.Instance["ExportOk"]);
        }
        catch (Exception ex)
        {
            MessageBox.Show($"{Loc.Instance["ExportFailed"]}\n{Loc.Instance.FormatError(ex)}", Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task DrainPrintsAsync(string ownerApp)
    {
        var printer = _rt.Settings.LabelPrinter;
        if (string.IsNullOrWhiteSpace(printer))
            return;
        try
        {
            var jobs = await _rt.Client.PendingPrintsAsync(ownerApp);
            foreach (var job in jobs)
            {
                RawPrinter.Send(printer, System.Text.Encoding.UTF8.GetBytes(job.Payload));
                await _rt.Client.CompletePrintAsync(job.Id);
            }
        }
        catch
        {
            /* la cola se reintenta en el siguiente refresco */
        }
    }

    private async Task RefreshDataAsync(bool force = false)
    {
        if (!_rt.Client.IsAuthenticated)
        {
            UpdateSessionStatus();
            UpdateEmptyHints();
            return;
        }
        if ((!force && _busy) || _refreshing) return;
        _rt.Client.ForgetStock();
        if (_rt.Client.ClaimsKnown && !_rt.Client.CanReadStock)
        {
            UpdateSessionStatus();
            ApplyPermissionGates();
            return;
        }

        _refreshing = true;
        try
        {
            var L = Loc.Instance;
            var warehouses = await _rt.Mapper.GetWarehousesAsync();
            _warehouses.Clear();
            foreach (var w in warehouses)
            {
                _warehouses.Add(new WarehouseRowVm
                {
                    Id = w.Id,
                    Code = w.Code,
                    Name = w.Name,
                    Rows = w.Rows,
                    Columns = w.Columns,
                    GridText = $"{w.Rows}×{w.Columns}",
                    SiteKind = w.SiteKind,
                });
            }
            NoWarehousesHint.Visibility = _warehouses.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            try
            {
                await _rt.OpsHub.SubscribeAsync(_warehouses.Select(w => w.Id));
            }
            catch
            {
                /* el aviso en vivo no bloquea la lectura */
            }
            await DrainPrintsAsync("productos");
            var prevWh = ParkWarehouseBox.SelectedValue as Guid?;
            _rebindParkWarehouse = true;
            try
            {
                ParkWarehouseBox.ItemsSource = _warehouses.ToList();
                if (prevWh is Guid keep && _warehouses.Any(w => w.Id == keep))
                    ParkWarehouseBox.SelectedValue = keep;
                else if (_warehouses.Count > 0)
                    ParkWarehouseBox.SelectedIndex = 0;
            }
            finally
            {
                _rebindParkWarehouse = false;
            }
            var nowWh = ParkWarehouseBox.SelectedValue as Guid?;
            if (prevWh is Guid before && nowWh != before)
                ClearPendingLot();
            SyncMapWarehousePicker();

            _users.Clear();
            if (_rt.Client.CanReadUsers)
            {
                try
                {
                    var users = await _rt.Client.GetUsersAsync();
                    foreach (var u in users)
                    {
                        _users.Add(new UserRowVm
                        {
                            Username = u.Username,
                            DisplayName = u.DisplayName,
                            RolesText = u.Roles.Count > 0 ? string.Join(", ", u.Roles) : "—",
                            ActiveText = u.IsActive ? L["Active"] : L["Inactive"],
                        });
                    }
                }
                catch (Exception ex)
                {
                    ShowStatusError(L.FormatError(ex));
                }
            }

            _current.Clear();
            foreach (var v in await _rt.Mapper.GetCurrentAsync())
                _current.Add(ToVm(v));
            PreloadParkQty(fromRefresh: true);

            var filter = HistoryFilter.Text?.Trim() ?? "";
            _history.Clear();
            foreach (var v in await _rt.Mapper.GetHistoryAsync(filter, 300))
                _history.Add(ToVm(v));

            var regFilter = RegistrosFilter.Text?.Trim() ?? "";
            var kind = (RegistrosKindBox.SelectedItem as ComboBoxItem)?.Tag as string ?? "all";
            var (log, auditLimited) = await _rt.Mapper.GetActivityLogAsync(regFilter, kind, 300);
            _registros.Clear();
            foreach (var e in log)
            {
                var kindLabel = L.LocalizeKind(e.Kind);
                var detail = e.Kind is "park" or "unpark"
                    ? $"{kindLabel} · {e.Detail}"
                    : e.Detail;
                _registros.Add(new ActivityRowVm
                {
                    TimeLocal = e.Utc.ToLocalTime().ToString("g"),
                    UserDisplayName = e.UserDisplayName,
                    Kind = kindLabel,
                    Detail = detail,
                    WarehouseName = e.WarehouseName ?? "—",
                    Bin = e.Bin ?? "—",
                    Source = e.Source,
                });
            }
            RegistrosAuditLimitedText.Visibility = auditLimited ? Visibility.Visible : Visibility.Collapsed;

            UpdateEmptyHints();
            UpdateKpisAndCharts();
            if (!_busy) UpdateSessionStatus();
            if (NavMap.IsChecked == true)
            {
                RebuildMapCanvas();
                UpdateMapCharts();
            }
        }
        catch (Exception ex)
        {
            ShowStatusError(Loc.Instance["Error"] + ": " + Loc.Instance.FormatError(ex));
        }
        finally
        {
            _refreshing = false;
        }
    }

    private void UpdateEmptyHints()
    {
        EmptyCurrentHint.Visibility = _current.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        CurrentGrid.Visibility = _current.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        EmptyHistoryHint.Visibility = _history.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        HistoryGrid.Visibility = _history.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        EmptyRegistrosHint.Visibility = _registros.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
        RegistrosGrid.Visibility = _registros.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        if (_rt.Client.IsAuthenticated && _rt.Client.ClaimsKnown && !_rt.Client.CanReadUsers)
        {
            EmptyUsersHint.Text = Loc.Instance["UsersNoPermission"];
            EmptyUsersHint.Visibility = Visibility.Visible;
            UsersGrid.Visibility = Visibility.Collapsed;
        }
        else
        {
            EmptyUsersHint.Text = Loc.Instance["EmptyUsers"];
            EmptyUsersHint.Visibility = _users.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            UsersGrid.Visibility = _users.Count == 0 ? Visibility.Collapsed : Visibility.Visible;
        }
    }

    private void ParkWarehouseBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!IsLoaded) return;
        UpdateKpisAndCharts();
        if (_suppressParkQty || _rebindParkWarehouse) return;
        ClearPendingLot();
        PreloadParkQty();
    }

    private void UpdateKpisAndCharts()
    {
        Guid? filter = ParkWarehouseBox.SelectedValue as Guid?;
        var dtoCurrent = _current.Select(v => new ProductPlacementDto
        {
            WarehouseId = v.WarehouseId,
            Model = v.Model,
            Bin = v.Bin,
            Color = v.Color,
            Row = v.Row,
            Position = v.Position,
            Quantity = v.Quantity,
            HasHeldStock = v.HasHeldStock,
            Lot = v.Lot,
        }).ToList();

        var snap = OccupancyStats.Compute(
            dtoCurrent,
            _warehouses.Select(w => (w.Id, w.Rows, w.Columns)),
            filter);

        if (filter is not null && snap.Capacity == 0 && _warehouses.Count > 0)
        {
            snap = OccupancyStats.Compute(
                dtoCurrent,
                _warehouses.Select(w => (w.Id, w.Rows, w.Columns)),
                null);
        }

        KpiParkedValue.Text = snap.Parked.ToString();
        KpiFillValue.Text = $"{snap.FillPercent:0.#}%";
        KpiFreeValue.Text = snap.Free.ToString();
        KpiModelsValue.Text = snap.DistinctModels.ToString();
        ApplyKpiFillWarn(snap.FillPercent);
        RenderModelChart(EstadoPlotModels, OccupancyStats.TopModels(snap.ByModel, othersLabel: Loc.Instance["ChartOtros"]));
    }

    private void ApplyKpiFillWarn(double fillPercent)
    {
        Brush fg;
        Brush bg;
        if (fillPercent >= 90)
        {
            fg = (Brush)FindResource("DangerBrush");
            bg = new SolidColorBrush(System.Windows.Media.Color.FromRgb(254, 226, 226));
        }
        else if (fillPercent >= 75)
        {
            fg = (Brush)FindResource("WarnBrush");
            bg = new SolidColorBrush(System.Windows.Media.Color.FromRgb(255, 237, 213));
        }
        else
        {
            fg = (Brush)FindResource("AccentDeepBrush");
            bg = (Brush)FindResource("SurfaceMutedBrush");
        }

        KpiFillValue.Foreground = fg;
        KpiFillCard.Background = bg;
    }

    private void RenderModelChart(ScottPlot.WPF.WpfPlot plot, IReadOnlyList<ModelStockRow> rows)
    {
        plot.Plot.Clear();
        PlotTheme.Apply(plot);
        var L = Loc.Instance;
        if (rows.Count == 0)
        {
            plot.Plot.Title(L["EmptyModelStock"]);
            plot.Refresh();
            return;
        }

        var positions = new double[rows.Count];
        var values = new double[rows.Count];
        var labels = new string[rows.Count];
        for (var i = 0; i < rows.Count; i++)
        {
            positions[i] = i + 1;
            values[i] = rows[i].Count;
            labels[i] = rows[i].Model.Length > 10 ? rows[i].Model[..9] + "…" : rows[i].Model;
        }

        var bars = plot.Plot.Add.Bars(positions, values);
        bars.Color = PlotTheme.Occ;
        plot.Plot.Axes.Bottom.TickGenerator = new ScottPlot.TickGenerators.NumericManual(positions, labels);
        plot.Plot.Axes.SetLimitsY(0, Math.Max(values.Max(), 1) * 1.25);
        plot.Plot.Title(L["ChartStockByModel"]);
        plot.Refresh();
    }

    private static ProductRowVm ToVm(ProductPlacementDto v) => new()
    {
        WarehouseId = v.WarehouseId,
        WarehouseName = v.WarehouseName,
        Model = v.Model,
        Bin = v.Bin,
        Color = v.Color ?? "—",
        Quantity = v.Quantity,
        Lot = v.Lot ?? "",
        LotQuantities = v.LotQuantities is { Count: > 0 }
            ? new Dictionary<string, decimal>(v.LotQuantities, StringComparer.OrdinalIgnoreCase)
            : new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase),
        Row = v.Row,
        Position = v.Position,
        UserDisplayName = v.UserDisplayName,
        CreatedAtUtc = v.CreatedAtUtc,
        TimeLocal = v.CreatedAtUtc.ToLocalTime().ToString("g"),
        Latitude = v.Latitude,
        Longitude = v.Longitude,
        GpsText = v.Latitude.HasValue && v.Longitude.HasValue ? $"{v.Latitude:F5}, {v.Longitude:F5}" : "—",
        HasHeldStock = v.HasHeldStock,
    };

    private void CurrentGrid_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (CurrentGrid.SelectedItem is not ProductRowVm row) return;
        FillParkForm(row);
    }

    private void FillParkForm(ProductRowVm row)
    {
        _suppressParkQty = true;
        try
        {
            if (_warehouses.Any(w => w.Id == row.WarehouseId))
                ParkWarehouseBox.SelectedValue = row.WarehouseId;
            ParkModelBox.Text = row.Model;
            ParkBinBox.Text = row.Bin;
            ParkColorBox.Text = row.Color == "—" ? "" : row.Color;
            ParkRowBox.Text = row.Row.ToString();
            ParkPosBox.Text = row.Position.ToString();
            ParkNotesBox.Text = "";
            ParkLotBox.Text = "";
            _pendingLot = null;
            _parkMaterialId = null;
            _parkQtyWarehouseId = row.WarehouseId;
            _parkQtyRow = row.Row;
            _parkQtyPos = row.Position;
            _parkQtyIdentityReady = true;
            _parkQtyDirty = false;
            ParkQtyBox.Text = row.HasHeldStock && row.Quantity <= 0
                ? ""
                : FormatSlotQty(QuantityForParkForm(row.WarehouseId, row.Row, row.Position));
        }
        finally
        {
            _suppressParkQty = false;
        }
    }

    private void PreloadParkQty(bool fromRefresh = false, bool lotChanged = false)
    {
        if (_suppressParkQty || !IsLoaded) return;
        if (ParkWarehouseBox.SelectedValue is not Guid whId) return;
        if (!int.TryParse(ParkRowBox.Text, out var row) || row < 1) return;
        if (!int.TryParse(ParkPosBox.Text, out var pos) || pos < 1) return;

        // Dirty box wins over refresh. A clean box must still pick up server qty after poll.
        if ((fromRefresh || lotChanged) && _parkQtyDirty)
            return;

        var sameIdentity = _parkQtyIdentityReady
            && _parkQtyWarehouseId == whId
            && _parkQtyRow == row
            && _parkQtyPos == pos;
        if (!fromRefresh && !lotChanged && sameIdentity)
            return;

        _parkQtyWarehouseId = whId;
        _parkQtyRow = row;
        _parkQtyPos = pos;
        _parkQtyIdentityReady = true;

        if (IsHeldOnly(whId, row, pos))
        {
            if (!_parkQtyDirty)
            {
                _suppressParkQty = true;
                try { ParkQtyBox.Text = ""; }
                finally { _suppressParkQty = false; }
            }
            return;
        }

        _suppressParkQty = true;
        try
        {
            ParkQtyBox.Text = FormatSlotQty(QuantityForParkForm(whId, row, pos));
            _parkQtyDirty = false;
        }
        finally
        {
            _suppressParkQty = false;
        }
    }

    private List<ProductRowVm> SlotRows(Guid warehouseId, int row, int pos) =>
        _current.Where(v => v.WarehouseId == warehouseId && v.Row == row && v.Position == pos).ToList();

    private bool CellHasHeldStock(Guid warehouseId, int row, int pos) =>
        SlotRows(warehouseId, row, pos).Any(v => v.HasHeldStock);

    private bool IsHeldOnly(Guid warehouseId, int row, int pos)
    {
        var rows = SlotRows(warehouseId, row, pos);
        return rows.Count > 0 && rows.All(v => v.Quantity <= 0) && rows.Any(v => v.HasHeldStock);
    }

    /// <summary>Cantidad disponible del material del formulario. No suma otros SKU de la misma plaza.
    /// Con lote pinned, usa solo la qty de ese lote (LotQuantities).</summary>
    private decimal QuantityForParkForm(Guid warehouseId, int row, int pos)
    {
        var rows = SlotRows(warehouseId, row, pos);
        if (rows.Count == 0) return 0;

        var bin = (ParkBinBox.Text ?? "").Trim();
        var dun = (ParkColorBox.Text ?? "").Trim();
        var model = (ParkModelBox.Text ?? "").Trim();
        var pinnedLot = ResolveParkLot();

        decimal Pick(ProductRowVm r)
        {
            if (string.IsNullOrWhiteSpace(pinnedLot))
                return r.Quantity;
            if (r.LotQuantities.TryGetValue(pinnedLot.Trim(), out var lotQty))
                return lotQty;
            if (SameCode(r.Lot, pinnedLot))
                return r.Quantity;
            return 0;
        }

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

    private decimal SlotAvailable(Guid warehouseId, int row, int pos) =>
        QuantityForParkForm(warehouseId, row, pos);

    private static bool SameCode(string? a, string? b)
    {
        var left = (a ?? "").Trim();
        var right = (b ?? "").Trim();
        if (left.Length == 0 || right.Length == 0 || left == "—" || right == "—")
            return false;
        return string.Equals(left, right, StringComparison.OrdinalIgnoreCase);
    }

    private static string FormatQty(decimal q) =>
        q == decimal.Truncate(q)
            ? decimal.Truncate(q).ToString(CultureInfo.InvariantCulture)
            : q.ToString("0.##", CultureInfo.InvariantCulture);

    /// <summary>Vacío → 1. Con stock → parte entera truncada (no se redondea hacia arriba).</summary>
    private static string FormatSlotQty(decimal q)
    {
        if (q <= 0) return "1";
        var whole = decimal.Truncate(q);
        if (whole > int.MaxValue) whole = int.MaxValue;
        if (whole < 1) return "0";
        return decimal.ToInt32(whole).ToString(CultureInfo.InvariantCulture);
    }

    private void ClearPendingLot()
    {
        _pendingLot = null;
        var notes = ParkNotesBox.Text?.Trim() ?? "";
        if (notes.StartsWith("lote ", StringComparison.OrdinalIgnoreCase))
            ParkNotesBox.Text = "";
    }

    private string? ResolveParkLot()
    {
        var typed = (ParkLotBox.Text ?? "").Trim();
        if (typed.Length > 0)
            return typed;
        if (!string.IsNullOrWhiteSpace(_pendingLot))
            return _pendingLot.Trim();
        var notes = ParkNotesBox.Text?.Trim() ?? "";
        if (notes.StartsWith("lote ", StringComparison.OrdinalIgnoreCase))
        {
            var rest = notes[5..].Trim();
            var cadIdx = rest.IndexOf(" cad ", StringComparison.OrdinalIgnoreCase);
            if (cadIdx > 0) rest = rest[..cadIdx].Trim();
            if (rest.Length > 0) return rest;
        }

        return null;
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

    private async void Scan_Click(object sender, RoutedEventArgs e)
    {
        if (_busy || !_rt.Client.IsAuthenticated) return;
        var code = string.IsNullOrWhiteSpace(ParkBinBox.Text) ? ParkColorBox.Text : ParkBinBox.Text;
        if (string.IsNullOrWhiteSpace(code))
        {
            MessageBox.Show(Loc.Instance["ParkInvalid"], Title);
            return;
        }

        if (!TryBeginBusy()) return;
        try
        {
            var hit = await _rt.Client.ScanAsync(code.Trim());
            if (hit is null)
            {
                ShowStatusOk(Loc.Instance["ScanNew"]);
                return;
            }

            if (hit.Kind is "Scale" or "Dimensioner" or "Infrared" or "Rfid")
            {
                ShowStatusOk(string.IsNullOrWhiteSpace(hit.ResolvedLabel) ? hit.Kind : hit.ResolvedLabel);
                return;
            }

            if (string.Equals(hit.Kind, "SSCC", StringComparison.OrdinalIgnoreCase))
            {
                MessageBox.Show(Loc.Instance["ScanSscc"], Title);
                return;
            }

            if (!string.IsNullOrWhiteSpace(hit.ResolvedLabel))
            {
                var parts = hit.ResolvedLabel.Split('·', 2);
                if (parts.Length == 2)
                    ParkModelBox.Text = parts[1].Trim();
            }

            if (hit.Gtin?.Length == 13)
                ParkBinBox.Text = hit.Gtin;
            else if (hit.Gtin?.Length == 14)
                ParkColorBox.Text = hit.Gtin;
            if (!string.IsNullOrWhiteSpace(hit.Gtin14))
                ParkColorBox.Text = hit.Gtin14;
            if (!string.IsNullOrWhiteSpace(hit.Lot))
                ParkLotBox.Text = hit.Lot.Trim();
            await RefreshParkLotButtonAsync(hit.ResolvedId);
            if (WarehousePlacementMapper.QuantityFromScan(hit.ScannedQuantity, hit.BaseUnits) is int scannedUnits)
            {
                ParkQtyBox.Text = scannedUnits.ToString(CultureInfo.InvariantCulture);
                _parkQtyDirty = true;
            }
            _pendingLot = string.IsNullOrWhiteSpace(hit.Lot) ? null : hit.Lot.Trim();
            if (!string.IsNullOrWhiteSpace(hit.Lot))
                ParkNotesBox.Text = hit.Expiry is DateOnly exp ? $"lote {hit.Lot} cad {exp:yyyy-MM-dd}" : $"lote {hit.Lot}";
            if (!string.IsNullOrWhiteSpace(hit.CommodityCode))
                ShowStatusOk(hit.CommodityCode);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async Task RefreshParkLotButtonAsync(Guid? materialId)
    {
        _parkMaterialId = materialId;
        _parkRequiresLot = false;
        if (materialId is Guid id)
        {
            try
            {
                var mat = await _rt.Client.FindMaterialAsync(id);
                _parkRequiresLot = mat?.RequiresLot == true;
            }
            catch
            {
                _parkRequiresLot = false;
            }
        }

        CreateLotButton.Visibility = _parkRequiresLot ? Visibility.Visible : Visibility.Collapsed;
    }

    private async void CreateLot_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (_parkMaterialId is not Guid id)
        {
            MessageBox.Show(Loc.Instance["Err_material_not_found"], Title);
            return;
        }

        var code = (ParkLotBox.Text ?? "").Trim();
        if (code.Length == 0)
        {
            MessageBox.Show(Loc.Instance["Err_lot_required"], Title);
            return;
        }

        if (!TryBeginBusy()) return;
        try
        {
            var lot = await _rt.Client.CreateLotAsync(id, code);
            ParkLotBox.Text = string.IsNullOrWhiteSpace(lot.Code) ? code : lot.Code;
            _pendingLot = ParkLotBox.Text.Trim();
            ShowStatusOk(_pendingLot);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void Park_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (!_rt.Client.IsAuthenticated)
        {
            MessageBox.Show(Loc.Instance["NeedLogin"], Title);
            return;
        }
        if (!_rt.Client.CanPark)
        {
            MessageBox.Show(Loc.Instance["NeedPermission"], Title);
            return;
        }

        if (ParkWarehouseBox.SelectedValue is not Guid warehouseId
            || !int.TryParse(ParkRowBox.Text, out var row) || row < 1
            || !int.TryParse(ParkPosBox.Text, out var pos) || pos < 1
            || string.IsNullOrWhiteSpace(ParkModelBox.Text)
            || (string.IsNullOrWhiteSpace(ParkBinBox.Text) && string.IsNullOrWhiteSpace(ParkColorBox.Text)))
        {
            MessageBox.Show(Loc.Instance["ParkInvalid"], Title);
            return;
        }

        if (CellHasHeldStock(warehouseId, row, pos))
        {
            MessageBox.Show(Loc.Instance["Err_position_has_held_stock"], Title);
            return;
        }

        int? moveRow = int.TryParse(MoveRowBox.Text, out var mr) && mr > 0 ? mr : null;
        int? movePos = int.TryParse(MovePosBox.Text, out var mp) && mp > 0 ? mp : null;
        if (!TryParseParkQty(ParkQtyBox.Text, out var qty))
        {
            MessageBox.Show(Loc.Instance["Err_qty_invalid"], Title);
            return;
        }

        var currentQty = SlotAvailable(warehouseId, row, pos);
        var parkConfirm = MessageBox.Show(
            string.Format(
                Loc.Instance["ParkConfirm"],
                (ParkModelBox.Text ?? "").Trim(),
                row,
                pos,
                FormatQty(currentQty),
                qty),
            Loc.Instance["Confirm"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (parkConfirm != MessageBoxResult.Yes)
            return;

        if ((decimal)qty < currentQty)
        {
            var reduce = MessageBox.Show(
                string.Format(Loc.Instance["ParkReduceConfirm"], FormatQty(currentQty - qty)),
                Loc.Instance["Confirm"],
                MessageBoxButton.YesNo,
                MessageBoxImage.Warning);
            if (reduce != MessageBoxResult.Yes)
                return;
        }

        if (!TryBeginBusy()) return;
        try
        {
            await _rt.Mapper.PutawayAsync(new ProductPlacementRequest
            {
                WarehouseId = warehouseId,
                Model = (ParkModelBox.Text ?? "").Trim(),
                Ean = (ParkBinBox.Text ?? "").Trim(),
                Dun = string.IsNullOrWhiteSpace(ParkColorBox.Text) ? null : ParkColorBox.Text.Trim(),
                Quantity = qty,
                Row = row,
                Position = pos,
                MoveRow = moveRow,
                MovePosition = movePos,
                Lot = ResolveParkLot(),
                Notes = string.IsNullOrWhiteSpace(ParkNotesBox.Text) ? null : ParkNotesBox.Text.Trim(),
            });
            _pendingLot = null;
            _parkQtyDirty = false;
            ShowStatusOk(Loc.Instance["ParkOk"]);
            await RefreshDataAsync(force: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.Instance.FormatError(ex), Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void Unpark_Click(object sender, RoutedEventArgs e)
    {
        if (_busy) return;
        if (!_rt.Client.IsAuthenticated)
        {
            MessageBox.Show(Loc.Instance["NeedLogin"], Title);
            return;
        }
        if (!_rt.Client.CanPark)
        {
            MessageBox.Show(Loc.Instance["NeedPermission"], Title);
            return;
        }

        if (ParkWarehouseBox.SelectedValue is not Guid warehouseId
            || !int.TryParse(ParkRowBox.Text, out var row) || row < 1
            || !int.TryParse(ParkPosBox.Text, out var pos) || pos < 1)
        {
            MessageBox.Show(Loc.Instance["UnparkInvalid"], Title);
            return;
        }

        var L = Loc.Instance;
        var code = (ParkBinBox.Text ?? "").Trim();
        if (code.Length == 0)
            code = (ParkColorBox.Text ?? "").Trim();

        Guid? onlyMaterial = null;
        if (code.Length > 0)
        {
            try
            {
                var hit = await _rt.Client.ScanAsync(code);
                if (hit?.Kind is "Scale" or "Dimensioner" or "Infrared" or "Rfid")
                {
                    MessageBox.Show(string.IsNullOrWhiteSpace(hit.ResolvedLabel) ? hit.Kind : hit.ResolvedLabel, Title);
                    return;
                }

                if (hit?.ResolvedId is Guid resolved
                    && resolved != Guid.Empty
                    && !string.Equals(hit.Kind, "SSCC", StringComparison.OrdinalIgnoreCase))
                    onlyMaterial = resolved;
            }
            catch (Exception ex)
            {
                MessageBox.Show(L.FormatError(ex), Title);
                return;
            }

            if (onlyMaterial is null)
            {
                MessageBox.Show(L["Err_material_not_found"], Title);
                return;
            }

            if (SlotRows(warehouseId, row, pos).Any(v =>
                    (SameCode(v.Bin, code) || SameCode(v.Color, code)) && v.HasHeldStock))
            {
                MessageBox.Show(L["Err_position_has_held_stock"], Title);
                return;
            }
        }
        else if (CellHasHeldStock(warehouseId, row, pos))
        {
            MessageBox.Show(L["Err_position_has_held_stock"], Title);
            return;
        }

        var label = string.IsNullOrWhiteSpace(ParkModelBox.Text) ? code : ParkModelBox.Text.Trim();
        var prompt = onlyMaterial is Guid
            ? string.Format(L["UnparkConfirmOne"], row, pos, label)
            : string.Format(L["UnparkConfirmAll"], row, pos);
        var confirm = MessageBox.Show(
            prompt,
            L["Confirm"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Question);
        if (confirm != MessageBoxResult.Yes)
            return;

        if (!TryBeginBusy()) return;
        try
        {
            await _rt.Mapper.ClearSlotAsync(warehouseId, row, pos, onlyMaterial);
            ShowStatusOk(L["UnparkOk"]);
            await RefreshDataAsync(force: true);
        }
        catch (Exception ex)
        {
            MessageBox.Show(L.FormatError(ex), Title);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void CurrentGrid_MouseDoubleClick(object sender, MouseButtonEventArgs e)
    {
        if (CurrentGrid.SelectedItem is not ProductRowVm row) return;
        FillParkForm(row);
        if (row.Latitude is null || row.Longitude is null) return;
        var url = $"https://www.google.com/maps?q={row.Latitude.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)},{row.Longitude.Value.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        Process.Start(new ProcessStartInfo(url) { UseShellExecute = true });
    }

    private sealed class WarehouseRowVm
    {
        public Guid Id { get; set; }
        public string Code { get; set; } = "";
        public string Name { get; set; } = "";
        public int Rows { get; set; }
        public int Columns { get; set; }
        public string GridText { get; set; } = "";
        public string SiteKind { get; set; } = "";
    }

    private sealed class UserRowVm
    {
        public string Username { get; set; } = "";
        public string DisplayName { get; set; } = "";
        public string RolesText { get; set; } = "";
        public string ActiveText { get; set; } = "";
    }

    private sealed class ProductRowVm
    {
        public Guid WarehouseId { get; set; }
        public string WarehouseName { get; set; } = "";
        public string Model { get; set; } = "";
        public string Bin { get; set; } = "";
        public string Color { get; set; } = "";
        public decimal Quantity { get; set; }
        public string Lot { get; set; } = "";
        public Dictionary<string, decimal> LotQuantities { get; set; } = new(StringComparer.OrdinalIgnoreCase);
        public int Row { get; set; }
        public int Position { get; set; }
        public string UserDisplayName { get; set; } = "";
        public DateTime CreatedAtUtc { get; set; }
        public string TimeLocal { get; set; } = "";
        public string GpsText { get; set; } = "";
        public double? Latitude { get; set; }
        public double? Longitude { get; set; }
        public bool HasHeldStock { get; set; }
    }

    private sealed class ActivityRowVm
    {
        public string TimeLocal { get; set; } = "";
        public string UserDisplayName { get; set; } = "";
        public string Kind { get; set; } = "";
        public string Detail { get; set; } = "";
        public string WarehouseName { get; set; } = "";
        public string Bin { get; set; } = "";
        public string Source { get; set; } = "";
    }
}
