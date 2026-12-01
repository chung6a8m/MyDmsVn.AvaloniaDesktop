using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Media.Imaging;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Views;
using SkiaSharp;

namespace GridLookupDock.Spike.Tests;

public sealed class GridThemeContrastTests(ITestOutputHelper output)
{
    [AvaloniaTheory]
    [InlineData(DataGridVisualLayoutMode.Virtualized, true)]
    [InlineData(DataGridVisualLayoutMode.Virtualized, false)]
    [InlineData(DataGridVisualLayoutMode.Nested, true)]
    [InlineData(DataGridVisualLayoutMode.Nested, false)]
    public void UnselectedProductTextAndGiftAreVisible(DataGridVisualLayoutMode mode, bool dark)
    {
        var view = new SalesGridView([new(21, "hộp"), new(9876, "hộp", gift: true)], mode);
        var window = new Window
        {
            Width = 680, Height = 320, Content = view,
            RequestedThemeVariant = dark ? ThemeVariant.Dark : ThemeVariant.Light
        };
        try
        {
            window.Show();
            AssertRowContrast(dark);
            window.RequestedThemeVariant = dark ? ThemeVariant.Light : ThemeVariant.Dark;
            AssertRowContrast(!dark);
        }
        finally { window.Close(); }

        void AssertRowContrast(bool darkTheme)
        {
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            using var frame = window.CaptureRenderedFrame();
            Assert.NotNull(frame);
            using var png = new MemoryStream();
            frame.Save(png, PngBitmapEncoderOptions.Default);
            png.Position = 0;
            using var bitmap = SKBitmap.Decode(png);
            var presenter = Assert.Single(view.Grid.GetVisualDescendants().OfType<DataGridRowsPresenter>());
            var origin = presenter.TranslatePoint(default, window)!.Value;
            // Sample the interiors of the second row's ProductId and Gift cells. Exclude
            // borders, headers, selection and the surrounding column/row backgrounds.
            int x = (int)origin.X, y = (int)(origin.Y + view.Grid.RowHeight);
            var paper = bitmap.GetPixel(x + 112, y + 4);
            Assert.Equal((byte)255, paper.Alpha);
            Assert.Equal(darkTheme, Luminance(paper) < 0.5);
            double textContrast = HighestContrast(x + 2, x + 95);
            double giftContrast = HighestContrast(x + 505, x + 595);
            // The retained display checkbox uses Fluent's disabled brush. Verify that it
            // is visible without imposing the interactive checkbox palette on it.
            var giftMinimum = mode == DataGridVisualLayoutMode.Nested ? 1.5 : 3;
            output.WriteLine($"{mode} {window.ActualThemeVariant}: product {textContrast:F2}:1, Gift {giftContrast:F2}:1.");
            Assert.True(textContrast >= 4.5 && giftContrast >= giftMinimum,
                $"{mode} {window.ActualThemeVariant} on {paper}: product {textContrast:F2}:1, Gift {giftContrast:F2}:1.");

            double HighestContrast(int left, int right)
            {
                double background = Luminance(paper) + 0.05;
                double highest = 1;
                for (int cy = y + 3; cy < y + 29; cy++)
                for (int cx = left; cx < right; cx++)
                {
                    double pixel = Luminance(bitmap.GetPixel(cx, cy)) + 0.05;
                    highest = Math.Max(highest, Math.Max(pixel, background) / Math.Min(pixel, background));
                }
                return highest;
            }
        }
    }

    private static double Luminance(SKColor color) =>
        0.2126 * Linear(color.Red) + 0.7152 * Linear(color.Green) + 0.0722 * Linear(color.Blue);

    private static double Linear(byte component)
    {
        double value = component / 255d;
        return value <= 0.04045 ? value / 12.92 : Math.Pow((value + 0.055) / 1.055, 2.4);
    }
}
