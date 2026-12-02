using Avalonia.Controls;
using Avalonia.Interactivity;

namespace MyDmsVn.AvaloniaDesktop.Features.Connection;

internal sealed partial class ConnectionView : UserControl
{
    public ConnectionView() => InitializeComponent();

    private ConnectionViewModel? ViewModel => DataContext as ConnectionViewModel;

    public void FocusInitialInput()
    {
        if (ViewModel?.IsConnected == true)
            SearchInput.Focus();
        else
            ProfileInput.Focus();
    }

    public void Deactivate()
    {
        PasswordInput.Text = null;
        ViewModel?.Deactivate();
    }

    private async void OnLogin(object? sender, RoutedEventArgs args)
    {
        var password = PasswordInput.Text ?? "";
        PasswordInput.Text = null;
        if (ViewModel is { } viewModel)
            await viewModel.SignInAsync(password);
    }
}
