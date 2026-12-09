using System.IO;
using System.Printing;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Documents;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace GestionAlmacenProductos.PC.Labels;

internal static class LabelPrintService
{
    private const double DipPerMm = 96.0 / 25.4;

    public static bool PrintPng(
        Window owner,
        byte[] pngBytes,
        double widthMm,
        double heightMm,
        int copies,
        string? documentName = null)
    {
        copies = Math.Clamp(copies, 1, 200);
        if (widthMm < 10 || heightMm < 10)
            throw new InvalidOperationException("label_size_invalid");
        if (pngBytes is not { Length: > 0 })
            throw new InvalidOperationException("label_png_failed");

        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return false;

        var pageWidth = widthMm * DipPerMm;
        var pageHeight = heightMm * DipPerMm;
        var ticket = dialog.PrintTicket ?? new PrintTicket();
        ticket.CopyCount = 1;
        ticket.PageMediaSize = new PageMediaSize(pageWidth, pageHeight);
        dialog.PrintTicket = ticket;

        var bmp = LoadPng(pngBytes);
        for (var i = 0; i < copies; i++)
        {
            var visual = new DrawingVisual();
            using (var dc = visual.RenderOpen())
            {
                dc.DrawRectangle(Brushes.White, null, new Rect(0, 0, pageWidth, pageHeight));
                dc.DrawImage(bmp, new Rect(0, 0, pageWidth, pageHeight));
            }

            var paginator = new SingleVisualPaginator(visual, pageWidth, pageHeight);
            dialog.PrintDocument(paginator, $"{documentName ?? "Etiqueta"} ({i + 1}/{copies})");
        }

        return true;
    }

    private static BitmapSource LoadPng(byte[] png)
    {
        using var ms = new MemoryStream(png);
        var decoder = new PngBitmapDecoder(ms, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
        var frame = decoder.Frames[0];
        frame.Freeze();
        return frame;
    }

    public static bool Print(
        Window owner,
        LabelContent content,
        LabelMediaPreset media,
        double customWidthMm,
        double customHeightMm,
        int copies)
    {
        copies = Math.Clamp(copies, 1, 200);
        var widthMm = media.Id == "custom" ? customWidthMm : media.WidthMm;
        var heightMm = media.Id == "custom" ? customHeightMm : media.HeightMm;
        if (widthMm < 10 || heightMm < 10)
            throw new InvalidOperationException("label_size_invalid");

        var dialog = new PrintDialog();
        if (dialog.ShowDialog() != true)
            return false;

        var ticket = dialog.PrintTicket ?? new PrintTicket();
        ticket.CopyCount = 1;

        if (media.IsSheet)
        {
            var pageW = media.WidthMm * DipPerMm;
            var pageH = media.HeightMm * DipPerMm;
            ticket.PageMediaSize = new PageMediaSize(PageMediaSizeName.ISOA4, pageW, pageH);
            dialog.PrintTicket = ticket;

            var cellW = media.WidthMm / media.Columns;
            var cellH = media.HeightMm / media.Rows;
            var perPage = media.Columns * media.Rows;
            var remaining = copies;
            var doc = new FixedDocument();
            while (remaining > 0)
            {
                var page = new FixedPage { Width = pageW, Height = pageH };
                var take = Math.Min(perPage, remaining);
                for (var i = 0; i < take; i++)
                {
                    var col = i % media.Columns;
                    var row = i / media.Columns;
                    var visual = LabelComposer.ComposeCell(content, cellW, cellH);
                    var host = new Border
                    {
                        Width = cellW * DipPerMm,
                        Height = cellH * DipPerMm,
                        Child = new VisualHost(visual),
                    };
                    FixedPage.SetLeft(host, col * cellW * DipPerMm);
                    FixedPage.SetTop(host, row * cellH * DipPerMm);
                    page.Children.Add(host);
                }

                var pageContent = new PageContent();
                ((System.Windows.Markup.IAddChild)pageContent).AddChild(page);
                doc.Pages.Add(pageContent);
                remaining -= take;
            }

            dialog.PrintDocument(doc.DocumentPaginator, content.Title);
            return true;
        }

        var pageWidth = widthMm * DipPerMm;
        var pageHeight = heightMm * DipPerMm;
        ticket.PageMediaSize = new PageMediaSize(pageWidth, pageHeight);
        dialog.PrintTicket = ticket;

        for (var i = 0; i < copies; i++)
        {
            var visual = LabelComposer.ComposeCell(content, widthMm, heightMm);
            var paginator = new SingleVisualPaginator(visual, pageWidth, pageHeight);
            dialog.PrintDocument(paginator, $"{content.Title} ({i + 1}/{copies})");
        }

        return true;
    }

    private sealed class VisualHost : FrameworkElement
    {
        private readonly Visual _visual;
        public VisualHost(Visual visual) => _visual = visual;
        protected override int VisualChildrenCount => 1;
        protected override Visual GetVisualChild(int index) => _visual;
    }

    private sealed class SingleVisualPaginator : DocumentPaginator
    {
        private readonly DrawingVisual _visual;
        private readonly Size _size;

        public SingleVisualPaginator(DrawingVisual visual, double width, double height)
        {
            _visual = visual;
            _size = new Size(width, height);
        }

        public override DocumentPage GetPage(int pageNumber) =>
            new(_visual, _size, new Rect(_size), new Rect(_size));

        public override bool IsPageCountValid => true;
        public override int PageCount => 1;
        public override Size PageSize
        {
            get => _size;
            set { }
        }

        public override IDocumentPaginatorSource Source => null!;
    }
}
