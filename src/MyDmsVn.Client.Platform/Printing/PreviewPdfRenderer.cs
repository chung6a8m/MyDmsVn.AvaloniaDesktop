using System.Globalization;
using System.Text;
using MigraDoc.DocumentObjectModel;
using MigraDoc.DocumentObjectModel.Tables;
using MigraDoc.Rendering;
using MyDmsVn.Client.Core.Documents.Printing;
using PdfSharp.Drawing;
using PdfSharp.Fonts;
using PdfSharp.Pdf;

namespace MyDmsVn.Client.Platform.Printing;

public sealed class PreviewPdfRenderer : IPreviewPdfRenderer
{
    private const double MarginMm = 12;
    private const double BodySize = 8.5;
    private const double CellHorizontalPadding = 3;
    private static readonly CultureInfo Vietnamese = CultureInfo.GetCultureInfo("vi-VN");
    private static readonly Color Rule = Color.FromRgb(206, 214, 224);
    private static readonly Color Muted = Color.FromRgb(71, 85, 105);

    static PreviewPdfRenderer()
    {
        GlobalFontSettings.FontResolver = new PreviewFontResolver();
        GlobalFontSettings.DefaultFontEncoding = PdfFontEncoding.Unicode;
        MigraDoc.PredefinedFontsAndChars.ErrorFontName = PreviewFontResolver.Family;
        MigraDoc.PredefinedFontsAndChars.Bullets.Level1FontName = PreviewFontResolver.Family;
        MigraDoc.PredefinedFontsAndChars.Bullets.Level2FontName = PreviewFontResolver.Family;
        MigraDoc.PredefinedFontsAndChars.Bullets.Level3FontName = PreviewFontResolver.Family;
    }

    public byte[] Render(PrintSnapshot snapshot, PrintOptions options)
    {
        (double widthMm, double heightMm) = options.PaperSize switch
        {
            PaperSize.A4 => (210, 297),
            PaperSize.A5 => (148, 210),
            _ => throw new ArgumentOutOfRangeException(nameof(options))
        };
        if (options.Landscape)
            (widthMm, heightMm) = (heightMm, widthMm);

        var document = new Document();
        var normal = document.Styles[StyleNames.Normal]!;
        normal.Font.Name = PreviewFontResolver.Family;
        normal.Font.Size = BodySize;
        normal.ParagraphFormat.SpaceAfter = 0;
        normal.ParagraphFormat.SpaceBefore = 0;

        Section section = document.AddSection();
        section.PageSetup.PageWidth = Unit.FromMillimeter(widthMm);
        section.PageSetup.PageHeight = Unit.FromMillimeter(heightMm);
        section.PageSetup.TopMargin = Unit.FromMillimeter(17);
        section.PageSetup.BottomMargin = Unit.FromMillimeter(15);
        section.PageSetup.LeftMargin = Unit.FromMillimeter(MarginMm);
        section.PageSetup.RightMargin = Unit.FromMillimeter(MarginMm);
        section.PageSetup.HeaderDistance = Unit.FromMillimeter(8);
        section.PageSetup.FooterDistance = Unit.FromMillimeter(8);

        double bodyWidthMm = widthMm - 2 * MarginMm;
        double bodyWidthPoints = Unit.FromMillimeter(bodyWidthMm).Point - 1;
        using var measure = XGraphics.CreateMeasureContext(new XSize(1, 1), XGraphicsUnit.Point,
            XPageDirection.Downwards, null);
        var bodyFont = new XFont(PreviewFontResolver.Family, BodySize);
        AddPageFurniture(section, snapshot.DocumentNumber, bodyWidthPoints, measure, bodyFont);
        AddSnapshotDetails(section, snapshot, bodyWidthPoints, measure, bodyFont);
        AddLines(section, snapshot, bodyWidthMm, measure, bodyFont);

        if (snapshot.TotalAmount is { } total)
        {
            var summary = section.AddParagraph($"Tổng tiền theo máy chủ: {Number(total)}");
            summary.Format.Font.Bold = true;
            summary.Format.Alignment = ParagraphAlignment.Right;
            summary.Format.SpaceBefore = 8;
        }

        var renderer = new PdfDocumentRenderer { Document = document };
        renderer.RenderDocument();
        using var pdf = renderer.PdfDocument;
        using var output = new MemoryStream();
        pdf.Save(output, closeStream: false);
        return output.ToArray();
    }

    private static void AddPageFurniture(Section section, string documentNumber, double width,
        XGraphics measure, XFont font)
    {
        var banner = section.Headers.Primary.AddParagraph("BẢN XEM TRƯỚC CỤC BỘ");
        banner.Format.Font.Bold = true;
        banner.Format.Font.Color = Muted;
        banner.Format.Borders.Bottom.Color = Rule;
        banner.Format.Borders.Bottom.Width = 0.5;
        banner.Format.Borders.DistanceFromBottom = 3;

        var footer = section.Footers.Primary.AddParagraph("Trang ");
        footer.AddPageField();
        footer.AddText(" / ");
        footer.AddNumPagesField();
        footer.Format.Alignment = ParagraphAlignment.Right;
        footer.Format.Font.Color = Muted;
        string reference = $"  ·  {Clean(documentNumber)}";
        // Keep the footer on one line. The body always prints the full document number.
        if (measure.MeasureString("Trang 9999 / 9999" + reference, font).Width <= width)
            footer.AddText(reference);
    }

    private static void AddSnapshotDetails(Section section, PrintSnapshot snapshot, double width,
        XGraphics measure, XFont bodyFont)
    {
        const double titleSize = 18;
        const double numberSize = 12;
        var title = section.AddParagraph();
        title.Format.Font.Size = titleSize;
        title.Format.Font.Bold = true;
        title.Format.KeepWithNext = true;
        title.Format.SpaceAfter = 3;
        AddWrapped(title, Clean(snapshot.DocumentKind), width, measure,
            new XFont(PreviewFontResolver.Family, titleSize, XFontStyleEx.Bold));

        var number = section.AddParagraph();
        number.Format.Font.Size = numberSize;
        number.Format.Font.Bold = true;
        number.Format.SpaceAfter = 5;
        AddWrapped(number, Clean(snapshot.DocumentNumber), width, measure,
            new XFont(PreviewFontResolver.Family, numberSize, XFontStyleEx.Bold));

        AddDetail("Trạng thái", snapshot.Status);
        AddDetail("Ngày chứng từ", snapshot.DocumentDate?.ToString("dd/MM/yyyy", Vietnamese));
        AddDetail("Kho", snapshot.Warehouse);
        AddDetail("Đối tác", snapshot.Party);
        AddDetail("Phiên bản", snapshot.Version);
        AddDetail("Đọc từ máy chủ",
            snapshot.RetrievedAt.ToOffset(TimeSpan.FromHours(7)).ToString("dd/MM/yyyy HH:mm:ss 'UTC'zzz", Vietnamese));
        var spacer = section.AddParagraph();
        spacer.Format.Font.Size = 4;
        spacer.Format.KeepWithNext = true;

        void AddDetail(string label, string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return;

            var detail = section.AddParagraph();
            detail.AddFormattedText($"{label}: ", TextFormat.Bold);
            AddWrapped(detail, Clean(value), width, measure, bodyFont);
            detail.Format.SpaceAfter = 2;
        }
    }

    private static void AddLines(Section section, PrintSnapshot snapshot, double bodyWidthMm,
        XGraphics measure, XFont bodyFont)
    {
        if (snapshot.Lines.Count == 0)
        {
            section.AddParagraph("Chứng từ chưa có dòng sản phẩm.");
            return;
        }

        bool hasPrice = snapshot.Lines.Any(line => line.UnitPrice is not null || line.Amount is not null);
        bool hasAmount = snapshot.Lines.Any(line => line.Amount is not null);
        double[] widths = hasPrice
            ? [bodyWidthMm * 0.42, bodyWidthMm * 0.27, bodyWidthMm * 0.31]
            : [bodyWidthMm * 0.64, bodyWidthMm * 0.36];
        var table = section.AddTable();
        table.Borders.Color = Rule;
        table.Borders.Width = 0.45;
        table.LeftPadding = CellHorizontalPadding;
        table.RightPadding = CellHorizontalPadding;
        table.Rows.LeftIndent = 0;
        foreach (double width in widths)
            table.AddColumn(Unit.FromMillimeter(width));

        var heading = table.AddRow();
        heading.HeadingFormat = true;
        heading.Format.Font.Bold = true;
        heading.Shading.Color = Color.FromRgb(237, 242, 247);
        SetRowPadding(heading);
        heading[0].AddParagraph("Sản phẩm");
        heading[1].AddParagraph("Số lượng");
        if (hasPrice)
            heading[2].AddParagraph(hasAmount ? "Đơn giá / Thành tiền" : "Đơn giá");

        var boldFont = new XFont(PreviewFontResolver.Family, BodySize, XFontStyleEx.Bold);
        int index = 0;
        foreach (PrintLine line in snapshot.Lines)
        {
            var row = table.AddRow();
            SetRowPadding(row);
            double productWidth = ContentWidth(widths[0]);
            var id = row[0].AddParagraph();
            id.Format.Font.Bold = true;
            AddWrapped(id, $"{++index}. ID SP {Clean(line.Code)}", productWidth, measure, boldFont);
            AddWrapped(row[0].AddParagraph(), Clean(line.Name), productWidth, measure, bodyFont);
            if (line.Gift)
                AddSmallLabel(row[0], "Hàng tặng");

            AddNumber(row[1], line.Quantity, widths[1], measure, bodyFont, false);
            if (!string.IsNullOrWhiteSpace(line.Unit))
                AddWrapped(row[1].AddParagraph(), Clean(line.Unit), ContentWidth(widths[1]), measure, bodyFont);

            if (hasPrice)
            {
                AddNumber(row[2], line.UnitPrice, widths[2], measure, bodyFont, false);
                if (hasAmount)
                {
                    AddSmallLabel(row[2], "Thành tiền");
                    AddNumber(row[2], line.Amount, widths[2], measure, boldFont, true);
                }
            }
        }
    }

    private static void SetRowPadding(Row row)
    {
        row.TopPadding = 3;
        row.BottomPadding = 3;
    }

    private static void AddSmallLabel(Cell cell, string label)
    {
        var caption = cell.AddParagraph(label);
        caption.Format.Font.Color = Muted;
        caption.Format.Font.Size = 7;
    }

    private static void AddNumber(Cell cell, decimal? number, double widthMm, XGraphics measure, XFont font, bool bold)
    {
        string text = number is { } value ? Number(value) : "—";
        var paragraph = cell.AddParagraph(text);
        paragraph.Format.Alignment = ParagraphAlignment.Right;
        paragraph.Format.Font.Bold = bold;
        double renderedWidth = measure.MeasureString(text, font).Width;
        double width = ContentWidth(widthMm);
        if (renderedWidth > width)
            paragraph.Format.Font.Size = BodySize * width / renderedWidth;
    }

    private static double ContentWidth(double mm) => Unit.FromMillimeter(mm).Point - 2 * CellHorizontalPadding - 1;

    // MigraDoc does not wrap a single overlong word. Break only such tokens at grapheme boundaries.
    private static void AddWrapped(Paragraph paragraph, string text, double width, XGraphics measure, XFont font)
    {
        string[] words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        for (int index = 0; index < words.Length; index++)
        {
            if (index > 0)
                paragraph.AddText(" ");

            string word = words[index];
            if (measure.MeasureString(word, font).Width <= width)
            {
                paragraph.AddText(word);
                continue;
            }

            var graphemes = StringInfo.GetTextElementEnumerator(word);
            var chunk = new StringBuilder();
            while (graphemes.MoveNext())
            {
                string grapheme = graphemes.GetTextElement();
                if (chunk.Length != 0 && measure.MeasureString(chunk.ToString() + grapheme, font).Width > width)
                {
                    paragraph.AddText(chunk.ToString());
                    paragraph.AddLineBreak();
                    chunk.Clear();
                }
                chunk.Append(grapheme);
            }
            paragraph.AddText(chunk.ToString());
        }
    }

    private static string Clean(string text) =>
        new string(text.Select(character => char.IsWhiteSpace(character) || char.IsControl(character) ? ' ' : character)
            .ToArray()).Normalize();

    private static string Number(decimal value) => value.ToString("#,0.############################", Vietnamese);
}
