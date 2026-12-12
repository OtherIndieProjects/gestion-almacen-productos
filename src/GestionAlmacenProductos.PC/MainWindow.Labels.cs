using System.Globalization;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media.Imaging;
using GestionAlmacenProductos.PC.Labels;
using GestionAlmacenProductos.PC.Localization;
using GestionAlmacenProductos.Shared.Logi;

namespace GestionAlmacenProductos.PC;

public partial class MainWindow
{
    private byte[]? _labelSymbolPng;
    private byte[]? _labelGlobalPng;
    private string? _labelSecondaryCode;
    private Guid? _labelMaterialId;
    private string? _labelSscc;
    private bool _labelsUiReady;

    private bool IsGlobalLabelMode => LabelModeBox.SelectedIndex != 0;

    private void InitLabelsUi()
    {
        if (_labelsUiReady) return;
        _labelsUiReady = true;
        LabelMediaBox.ItemsSource = LabelMediaPreset.All;
        LabelMediaBox.SelectedIndex = 4; // 100x150
        LabelFormatBox.ItemsSource = LabelSymbology.Formats;
        LabelFormatBox.SelectedItem = "auto";
        RefreshLabelModeItems(selectGlobal: true);
        LabelGlobalStyleBox.ItemsSource = GlobalLabelStyleOption.All;
        LabelGlobalStyleBox.SelectedIndex = 0;
        LabelOrientationBox.ItemsSource = GlobalLabelOrientationOption.All;
        LabelOrientationBox.SelectedIndex = 0;
        ApplyLabelModeUi();
    }

    private void RefreshLabelModeItems(bool selectGlobal)
    {
        var idx = selectGlobal ? 1 : Math.Max(0, LabelModeBox.SelectedIndex);
        LabelModeBox.ItemsSource = new[]
        {
            Loc.Instance["LabelModeSymbol"],
            Loc.Instance["LabelModeGlobal"],
        };
        LabelModeBox.SelectedIndex = idx;
    }

    private void LabelModeBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (!_labelsUiReady) return;
        ApplyLabelModeUi();
    }

    private void ApplyLabelModeUi()
    {
        var global = IsGlobalLabelMode;
        LabelGlobalStylePanel.Visibility = global ? Visibility.Visible : Visibility.Collapsed;
        LabelOrientationPanel.Visibility = global ? Visibility.Visible : Visibility.Collapsed;
        LabelFormatPanel.Visibility = global ? Visibility.Collapsed : Visibility.Visible;
    }

    private void LabelMediaBox_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        var custom = LabelMediaBox.SelectedItem is LabelMediaPreset { Id: "custom" };
        LabelCustomWidthBox.IsEnabled = custom;
        LabelCustomHeightBox.IsEnabled = custom;
    }

    private async void LabelScan_Click(object sender, RoutedEventArgs e)
    {
        if (!_rt.Client.IsAuthenticated)
        {
            MessageBox.Show(this, Loc.Instance["NeedLogin"], Loc.Instance["Error"], MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        var code = (LabelCodeBox.Text ?? "").Trim();
        if (code.Length == 0)
        {
            LabelStatusText.Text = Loc.Instance["LabelNeedCode"];
            return;
        }

        if (!TryBeginBusy()) return;
        try
        {
            var hit = await _rt.Client.ScanAsync(code);
            if (hit is null)
            {
                LabelStatusText.Text = Loc.Instance["LabelScanUnknown"];
                LabelTitleBox.Text = string.IsNullOrWhiteSpace(LabelTitleBox.Text) ? code : LabelTitleBox.Text;
                _labelMaterialId = null;
                await RefreshLabelBarcodeListAsync(null);
                return;
            }

            if (hit.Kind is "Scale" or "Dimensioner" or "Infrared" or "Rfid")
            {
                LabelStatusText.Text = string.IsNullOrWhiteSpace(hit.ResolvedLabel) ? hit.Kind : hit.ResolvedLabel;
                return;
            }

            _labelMaterialId = hit.ResolvedId;
            _labelSscc = hit.Sscc;

            if (string.Equals(hit.Kind, "SSCC", StringComparison.OrdinalIgnoreCase))
            {
                LabelStatusText.Text = Loc.Instance["ScanSscc"];
                LabelCodeBox.Text = hit.Sscc ?? code;
                LabelFormatBox.SelectedItem = "code128";
                if (LabelGlobalStyleBox.Items.Count > 0)
                    LabelGlobalStyleBox.SelectedItem = GlobalLabelStyleOption.All.First(s => s.Id == "logisticsUnit");
            }
            else
            {
                LabelCodeBox.Text = hit.Gtin ?? hit.Gtin14 ?? code;
                _labelSecondaryCode = hit.Gtin14 is not null && hit.Gtin is not null && hit.Gtin14 != hit.Gtin
                    ? hit.Gtin14
                    : null;
                if (!string.IsNullOrWhiteSpace(hit.ResolvedLabel))
                    LabelTitleBox.Text = hit.ResolvedLabel!;
                if (!string.IsNullOrWhiteSpace(hit.Lot))
                    LabelLotBox.Text = hit.Lot!;
                if (hit.Expiry is DateOnly exp)
                    LabelExpiryBox.Text = exp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                if (!string.IsNullOrWhiteSpace(hit.CommodityCode))
                    LabelCommodityBox.Text = hit.CommodityCode!;
            }

            await RefreshLabelBarcodeListAsync(hit.ResolvedId);
            LabelStatusText.Text = Loc.Instance["LabelScanOk"];
            await BuildLabelPreviewAsync();
        }
        catch (Exception ex)
        {
            LabelStatusText.Text = Loc.Instance.FormatError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void LabelBarcodeList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (LabelBarcodeList.SelectedItem is not LogiMaterialBarcodeRow row)
            return;
        LabelCodeBox.Text = row.Value;
        LabelFormatBox.SelectedItem = row.Scheme.ToLowerInvariant() switch
        {
            "gtin13" => "ean13",
            "gtin14" => "itf14",
            "gtin8" => "ean8",
            "gtin12" => "upca",
            _ => "auto",
        };
        await BuildLabelPreviewAsync();
    }

    private async void LabelPreview_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBeginBusy()) return;
        try
        {
            await BuildLabelPreviewAsync();
            LabelStatusText.Text = Loc.Instance["LabelPreviewOk"];
        }
        catch (GlobalLabelFitException fit)
        {
            OfferLargerMedia(fit);
        }
        catch (Exception ex)
        {
            LabelStatusText.Text = Loc.Instance.FormatError(ex);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private async void LabelPrint_Click(object sender, RoutedEventArgs e)
    {
        if (!TryBeginBusy()) return;
        try
        {
            await BuildLabelPreviewAsync();
            if (!int.TryParse(LabelCopiesBox.Text?.Trim(), out var copies) || copies < 1)
                copies = 1;
            var (widthMm, heightMm) = ResolveLabelMediaMm();

            bool printed;
            if (IsGlobalLabelMode)
            {
                if (_labelGlobalPng is null)
                    throw new InvalidOperationException("label_png_failed");
                printed = LabelPrintService.PrintPng(
                    this,
                    _labelGlobalPng,
                    widthMm,
                    heightMm,
                    copies,
                    LabelTitleBox.Text);
            }
            else
            {
                var content = BuildLabelContent();
                var media = LabelMediaBox.SelectedItem as LabelMediaPreset ?? LabelMediaPreset.All[0];
                _ = double.TryParse(LabelCustomWidthBox.Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var cw);
                _ = double.TryParse(LabelCustomHeightBox.Text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var ch);
                if (cw < 10) cw = 70;
                if (ch < 10) ch = 40;
                printed = LabelPrintService.Print(this, content, media, cw, ch, copies);
            }

            LabelStatusText.Text = printed ? Loc.Instance["LabelPrintOk"] : Loc.Instance["LabelPrintCancel"];
        }
        catch (GlobalLabelFitException fit)
        {
            OfferLargerMedia(fit);
        }
        catch (Exception ex)
        {
            LabelStatusText.Text = Loc.Instance.FormatError(ex);
            MessageBox.Show(this, Loc.Instance.FormatError(ex), Loc.Instance["Error"], MessageBoxButton.OK, MessageBoxImage.Warning);
        }
        finally
        {
            SetBusy(false);
        }
    }

    private void OfferLargerMedia(GlobalLabelFitException fit)
    {
        var msg = string.Format(
            CultureInfo.CurrentCulture,
            Loc.Instance["LabelFitSuggest"],
            fit.RecommendedWidthMm.ToString("0.##", CultureInfo.InvariantCulture),
            fit.RecommendedHeightMm.ToString("0.##", CultureInfo.InvariantCulture));
        LabelStatusText.Text = msg;
        var accept = MessageBox.Show(
            this,
            msg,
            Loc.Instance["LabelFitTitle"],
            MessageBoxButton.YesNo,
            MessageBoxImage.Question) == MessageBoxResult.Yes;
        if (!accept)
            return;

        LabelMediaBox.SelectedItem = LabelMediaPreset.All.First(m => m.Id == "custom");
        LabelCustomWidthBox.Text = fit.RecommendedWidthMm.ToString("0.##", CultureInfo.InvariantCulture);
        LabelCustomHeightBox.Text = fit.RecommendedHeightMm.ToString("0.##", CultureInfo.InvariantCulture);
    }

    private async Task RefreshLabelBarcodeListAsync(Guid? materialId)
    {
        LabelBarcodeList.ItemsSource = null;
        if (materialId is not Guid id)
            return;
        var rows = await _rt.Client.ListMaterialBarcodesAsync(id);
        LabelBarcodeList.ItemsSource = rows;
        LabelBarcodeList.DisplayMemberPath = nameof(LogiMaterialBarcodeRow.Value);
    }

    private async Task BuildLabelPreviewAsync()
    {
        if (!_rt.Client.IsAuthenticated)
            throw new InvalidOperationException("need_login");

        var (widthMm, heightMm) = ResolveLabelMediaMm();
        if (IsGlobalLabelMode)
        {
            if (_labelMaterialId is not Guid materialId)
                throw new InvalidOperationException("label_need_material");

            var style = (LabelGlobalStyleBox.SelectedItem as GlobalLabelStyleOption)?.Id ?? "passport";
            var orientation = (LabelOrientationBox.SelectedItem as GlobalLabelOrientationOption)?.Id ?? "portrait";
            Guid? lotId = null;
            var lotCode = LabelLotBox.Text?.Trim();
            if (!string.IsNullOrWhiteSpace(lotCode))
            {
                var lots = await _rt.Client.ListLotsAsync(materialId);
                lotId = lots.FirstOrDefault(l =>
                        string.Equals(l.Code, lotCode, StringComparison.OrdinalIgnoreCase))
                    ?.Id;
                if (lotId is null)
                    throw new InvalidOperationException("lot_not_found");
            }
            _labelGlobalPng = await _rt.Client.GetGlobalLabelPngAsync(
                materialId,
                style,
                orientation,
                widthMm,
                heightMm,
                203,
                _labelSscc,
                lotId);
            LabelPreviewImage.Source = LoadPngBitmap(_labelGlobalPng);
            return;
        }

        var content = BuildLabelContent();
        var (pxW, pxH) = LabelComposer.SymbolPixelsForMedia(widthMm, heightMm);
        var format = ResolveLabelFormat(content.Code);
        content.Format = format;
        _labelSymbolPng = await _rt.Client.GetLabelPngAsync(format, content.Code, pxW, pxH, 203);
        content.SymbolPng = _labelSymbolPng;
        LabelPreviewImage.Source = LabelComposer.RenderPreview(content, widthMm, heightMm, scale: 2.2);
    }

    private (double WidthMm, double HeightMm) ResolveLabelMediaMm()
    {
        var media = LabelMediaBox.SelectedItem as LabelMediaPreset ?? LabelMediaPreset.All[0];
        var widthMm = media.Id == "custom"
            ? ParseMm(LabelCustomWidthBox.Text, 70)
            : (media.IsSheet ? media.WidthMm / media.Columns : media.WidthMm);
        var heightMm = media.Id == "custom"
            ? ParseMm(LabelCustomHeightBox.Text, 40)
            : (media.IsSheet ? media.HeightMm / media.Rows : media.HeightMm);
        return (widthMm, heightMm);
    }

    private LabelContent BuildLabelContent()
    {
        var code = (LabelCodeBox.Text ?? "").Trim();
        if (code.Length == 0)
            throw new InvalidOperationException("label_need_code");
        return new LabelContent
        {
            Title = (LabelTitleBox.Text ?? "").Trim(),
            Code = code,
            SecondaryCode = _labelSecondaryCode,
            Lot = NullIfEmpty(LabelLotBox.Text),
            Expiry = NullIfEmpty(LabelExpiryBox.Text),
            Commodity = NullIfEmpty(LabelCommodityBox.Text),
            Origin = NullIfEmpty(LabelOriginBox.Text),
            Format = ResolveLabelFormat(code),
            SymbolPng = _labelSymbolPng,
        };
    }

    private string ResolveLabelFormat(string code)
    {
        var selected = LabelFormatBox.SelectedItem as string ?? "auto";
        return string.Equals(selected, "auto", StringComparison.OrdinalIgnoreCase)
            ? LabelSymbology.AutoFormat(code)
            : selected;
    }

    private static BitmapSource LoadPngBitmap(byte[] png)
    {
        using var ms = new MemoryStream(png);
        var decoder = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        frame.Freeze();
        return frame;
    }

    private static double ParseMm(string? text, double fallback) =>
        double.TryParse(text?.Trim(), NumberStyles.Float, CultureInfo.InvariantCulture, out var v) && v >= 10
            ? v
            : fallback;

    private static string? NullIfEmpty(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();
}
