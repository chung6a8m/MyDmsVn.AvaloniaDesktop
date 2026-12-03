using System.Globalization;
using System.Text;
using MyDmsVn.Client.Core.Documents.Printing;
using MyDmsVn.Client.Core.Reads;
using MyDmsVn.Client.Platform.Printing;
using PdfSharp.Pdf.IO;

namespace MyDmsVn.Client.Platform.Tests;

public sealed class PrintPreviewPdfTests
{
    [Theory]
    [InlineData(PaperSize.A4, false, 595, 842)]
    [InlineData(PaperSize.A4, true, 842, 595)]
    [InlineData(PaperSize.A5, false, 420, 595)]
    [InlineData(PaperSize.A5, true, 595, 420)]
    public void FitsSelectedPaperAndEmbedsVietnameseFontAcrossMultiplePages(
        PaperSize size, bool landscape, double width, double height)
    {
        byte[] pdf = new PreviewPdfRenderer().Render(SalesFixture(), new(size, landscape));
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);

        Assert.True(document.PageCount > 1);
        foreach (var page in document.Pages)
        {
            Assert.InRange(page.Width.Point, width - 1, width + 1);
            Assert.InRange(page.Height.Point, height - 1, height + 1);
        }

        string structure = Encoding.ASCII.GetString(pdf);
        Assert.Contains("/ToUnicode", structure, StringComparison.Ordinal);
        Assert.Contains("/FontFile2", structure, StringComparison.Ordinal);
        Assert.Contains("Noto#20Sans", structure, StringComparison.Ordinal);
    }

    [Fact]
    public void ReceiptWithUnitCostsSpansMultipleA5Pages()
    {
        byte[] pdf = new PreviewPdfRenderer().Render(ReceiptFixture(), new(PaperSize.A5, false));
        using var stream = new MemoryStream(pdf);
        using var document = PdfReader.Open(stream, PdfDocumentOpenMode.Import);
        Assert.True(document.PageCount > 1);
        foreach (var page in document.Pages)
        {
            Assert.InRange(page.Width.Point, 419, 420);
            Assert.InRange(page.Height.Point, 595, 596);
        }
    }

    internal static int WriteFixtures(string directory)
    {
        Directory.CreateDirectory(directory);
        foreach (PaperSize size in Enum.GetValues<PaperSize>())
        foreach (bool landscape in new[] { false, true })
        {
            string orientation = landscape ? "landscape" : "portrait";
            File.WriteAllBytes(Path.Combine(directory, $"sales-{size}-{orientation}.pdf"),
                new PreviewPdfRenderer().Render(SalesFixture(), new(size, landscape)));
        }

        File.WriteAllBytes(Path.Combine(directory, "receipt-A5-portrait.pdf"),
            new PreviewPdfRenderer().Render(ReceiptFixture(), new(PaperSize.A5, false)));
        File.WriteAllBytes(Path.Combine(directory, "long-header-A5-portrait.pdf"),
            new PreviewPdfRenderer().Render(ReceiptFixture() with
            {
                DocumentKind = "Phiếu nhập " + new string('M', 65),
                DocumentNumber = "PN-" + new string('9', 73),
                Warehouse = "Kho - " + new string('W', 100),
                Party = "Đối tác - " + new string('V', 100),
                Lines = [new PrintLine("17001", "Sản phẩm " + new string('X', 110), null, 19.7501m, null, false)]
            }, new(PaperSize.A5, false)));
        return 0;
    }

    private static PrintSnapshot SalesFixture() => new(
        "Phiếu bán hàng", "BH-00042", "Đã ghi sổ", new DateOnly(2026, 12, 3), "Kho Đà Nẵng",
        "Cửa hàng Nguyễn Huệ", "AAAAAAAAAHM=", new DateTimeOffset(2026, 12, 3, 8, 17, 0, TimeSpan.Zero),
        Enumerable.Range(1, 85).Select(number => new PrintLine(
            (17000 + number).ToString(CultureInfo.InvariantCulture),
            number == 1
                ? "Nước mắm nhĩ đặc biệt - Cơ sở Đặng Thị Hồng Nhung (chi nhánh Nguyễn Trãi)"
                : $"Hộp quà cà phê rang xay số {number:D3}",
            "Hộp", 1234567890123.4567m, 9812345678901.2345m, number == 2,
            number == 2 ? 0m : 14678.0001m)).ToArray(), 1232952.0084m);

    private static PrintSnapshot ReceiptFixture() => new(
        "Phiếu nhập hàng", "PN-00324", "Đã ghi sổ", new DateOnly(2026, 12, 3), "Kho Đà Nẵng", null,
        "AAAAAAAAAEE=", new DateTimeOffset(2026, 12, 3, 8, 30, 0, TimeSpan.Zero),
        Enumerable.Range(1, 45)
            .Select(number => new ReceiptLine(number, number, 17000 + number, 19.7501m,
                number == 1 ? 999999999999999.9999m : 120m + number + 0.0001m,
                $"Bột nghệ nguyên chất số {number:D2}", true))
            .Select(line => new PrintLine(line.ProductId.ToString(CultureInfo.InvariantCulture),
                line.ProductDisplayName!, null, line.Quantity, line.UnitCost, false))
            .ToArray());
}
