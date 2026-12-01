using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Headless.XUnit;
using Avalonia.Input;
using Avalonia.Threading;
using GridLookupDock.Spike.Lookup;
using GridLookupDock.Spike.Views;
using Xunit;

namespace GridLookupDock.Spike.Tests;

public sealed class LookupControlTests
{
    [AvaloniaFact]
    public async Task FilterAndKeyboard_SelectStableProductWithUnit()
    {
        using LookupController lookup = new(new SyntheticProductLookup());
        ProductLookupView view = new() { DataContext = lookup };
        Window window = new() { Content = view, Width = 500, Height = 220 };
        try
        {
            window.Show();
            List<ProductOption> chosen = [];
            view.ProductChosen += chosen.Add;
            TextBox filter = view.FindControl<TextBox>("ProductFilter")!;
            filter.Focus();
            window.KeyTextInput("trà");
            await WaitForResults(lookup);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal(new[] { 208, 319 }, lookup.Items.Select(item => item.ProductId));

            window.KeyPressQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.ArrowDown, RawInputModifiers.None);
            window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            window.KeyReleaseQwerty(PhysicalKey.Enter, RawInputModifiers.None);
            Assert.Equal(new ProductOption(208, "TR-02", "Trà sen", "Hộp"), Assert.Single(chosen));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task PointerSelection_ReturnsClickedProductAfterFiltering()
    {
        using LookupController lookup = new(new SyntheticProductLookup());
        ProductLookupView view = new() { DataContext = lookup };
        Window window = new() { Content = view, Width = 500, Height = 220 };
        try
        {
            window.Show();
            List<ProductOption> chosen = [];
            view.ProductChosen += chosen.Add;
            view.FindControl<TextBox>("ProductFilter")!.Focus();
            window.KeyTextInput("trà");
            await WaitForResults(lookup);
            Dispatcher.UIThread.RunJobs();
            window.UpdateLayout();
            ListBox results = view.FindControl<ListBox>("ProductResults")!;
            Control row = Assert.IsType<ListBoxItem>(results.ContainerFromIndex(1));
            Click(window, row);
            Click(window, view.FindControl<Button>("AddProduct")!);
            Assert.Equal(new ProductOption(319, "TR-03", "Trà xanh", "Túi"), Assert.Single(chosen));
        }
        finally
        {
            window.Close();
        }
    }

    [AvaloniaFact]
    public async Task QueryStates_AreVisibleInActualView()
    {
        DeferredProducts provider = new();
        using LookupController lookup = new(provider);
        ProductLookupView view = new() { DataContext = lookup };
        Window window = new() { Content = view, Width = 500, Height = 220 };
        try
        {
            window.Show();
            TextBlock status = view.FindControl<TextBlock>("LookupStatus")!;
            Assert.True(lookup.IsLoading);
            Assert.True(status.IsVisible);
            Assert.Equal(lookup.Status, status.Text);

            Task pending = lookup.QueryAsync("nothing");
            provider.Complete("nothing");
            await pending;
            Assert.True(status.IsVisible);
            Assert.Contains("Không có", status.Text);
            pending = lookup.QueryAsync("error");
            provider.Fail("error");
            await pending;
            Assert.True(status.IsVisible);
            Assert.Equal(lookup.Error, status.Text);
            provider.Complete("");
        }
        finally
        {
            window.Close();
        }
    }

    private static async Task WaitForResults(LookupController lookup)
    {
        if (!lookup.IsLoading)
            return;

        TaskCompletionSource completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
        void OnChanged(object? sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName == nameof(lookup.IsLoading) && !lookup.IsLoading)
                completed.TrySetResult();
        }
        lookup.PropertyChanged += OnChanged;
        try
        {
            await completed.Task.WaitAsync(TimeSpan.FromSeconds(5), TestContext.Current.CancellationToken);
        }
        finally
        {
            lookup.PropertyChanged -= OnChanged;
        }
    }

    private static void Click(Window window, Control control)
    {
        Point point = control.TranslatePoint(new Point(control.Bounds.Width / 2, control.Bounds.Height / 2), window)!.Value;
        window.MouseDown(point, MouseButton.Left);
        window.MouseUp(point, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }
}
