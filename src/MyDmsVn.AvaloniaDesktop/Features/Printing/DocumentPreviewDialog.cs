using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Platform.Storage;
using MyDmsVn.Client.Core.Documents.Printing;
using MyDmsVn.Client.Core.Session;
using MyDmsVn.Client.Platform.Printing;

namespace MyDmsVn.AvaloniaDesktop.Features.Printing;

internal sealed class DocumentPreviewDialog : Window
{
    private readonly ComboBox _paper = new() { ItemsSource = new[] { "A4", "A5" }, SelectedIndex = 0 };
    private readonly ComboBox _orientation = new() { ItemsSource = new[] { "Dọc", "Ngang" }, SelectedIndex = 0 };
    private readonly Button _save = new() { Content = "Lưu PDF" };
    private readonly Button _open = new() { Name = "OpenForPrintButton", Content = "Mở PDF để in" };
    private readonly TextBlock _message = new() { Name = "PreviewMessage", TextWrapping = TextWrapping.Wrap };
    private CancellationTokenSource? _operation;

    public DocumentPreviewDialog(PrintPreviewRequest request, IPreviewPdfRenderer renderer, PdfPreviewLauncher viewer)
    {
        Title = "Bản xem trước PDF";
        Width = 510;
        SizeToContent = SizeToContent.Height;
        CanResize = false;
        ShowInTaskbar = false;
        WindowStartupLocation = WindowStartupLocation.CenterOwner;
        AutomationProperties.SetName(_paper, "Khổ giấy");
        AutomationProperties.SetName(_orientation, "Hướng giấy");
        var close = new Button { Content = "Đóng", IsCancel = true };
        close.Click += (_, _) => Close();
        Closed += (_, _) => _operation?.Cancel();
        KeyDown += (_, args) =>
        {
            if (args.Key == Key.Escape)
            {
                args.Handled = true;
                Close();
            }
        };
        _save.Click += async (_, _) => await RunAsync(true, request, renderer, viewer);
        _open.Click += async (_, _) => await RunAsync(false, request, renderer, viewer);
        Content = new StackPanel
        {
            Margin = new Thickness(20),
            Spacing = 12,
            Children =
            {
                new TextBlock
                {
                    Text = "PDF ghi lại chi tiết phiếu vừa đọc từ máy chủ tại thời điểm xuất. In từ trình xem PDF của hệ điều hành.",
                    TextWrapping = TextWrapping.Wrap
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children =
                    {
                        new TextBlock { Text = "Khổ giấy", VerticalAlignment = VerticalAlignment.Center }, _paper,
                        new TextBlock { Text = "Hướng giấy", VerticalAlignment = VerticalAlignment.Center }, _orientation
                    }
                },
                new StackPanel
                {
                    Orientation = Orientation.Horizontal,
                    Spacing = 8,
                    Children = { _save, _open, close }
                },
                _message
            }
        };
    }

    private async Task RunAsync(bool save, PrintPreviewRequest request, IPreviewPdfRenderer renderer, PdfPreviewLauncher viewer)
    {
        if (_operation is not null)
            return;

        using var operation = new CancellationTokenSource();
        _operation = operation;
        var token = operation.Token;
        _save.IsEnabled = _open.IsEnabled = _paper.IsEnabled = _orientation.IsEnabled = false;
        _message.Text = "";
        try
        {
            PdfExportDestination? target = null;
            if (save)
            {
                if (!StorageProvider.CanSave)
                {
                    _message.Text = "Hộp thoại lưu tệp không khả dụng.";
                    return;
                }

                using var destination = await StorageProvider.SaveFilePickerAsync(new FilePickerSaveOptions
                {
                    Title = "Lưu bản xem trước PDF",
                    SuggestedFileName = request.SuggestedFileName,
                    DefaultExtension = "pdf",
                    FileTypeChoices = [new FilePickerFileType("PDF") { Patterns = ["*.pdf"], MimeTypes = ["application/pdf"] }],
                    ShowOverwritePrompt = true
                });
                if (destination is null)
                    return;
                if (destination.TryGetLocalPath() is not { } path)
                {
                    _message.Text = "Chọn vị trí trên hệ thống tệp để lưu PDF.";
                    return;
                }
                target = PdfFileExporter.CaptureDestination(path);
            }

            _message.Text = "Đang tạo PDF…";
            var options = new PrintOptions(_paper.SelectedIndex == 1 ? PaperSize.A5 : PaperSize.A4, _orientation.SelectedIndex == 1);
            var snapshot = await request.LoadAsync(token);
            var bytes = await Task.Run(() => renderer.Render(snapshot, options), token);
            token.ThrowIfCancellationRequested();

            bool handoffDenied = false;
            bool Release(Action publish)
            {
                token.ThrowIfCancellationRequested();
                handoffDenied = !request.TryRelease(publish);
                return !handoffDenied;
            }

            bool success = target is null
                ? await viewer.OpenAsync(bytes, Release, token)
                : await PdfFileExporter.SaveAsync(target, bytes, Release, token);
            token.ThrowIfCancellationRequested();
            _message.Text = success ? (save ? "Đã lưu PDF." : "Đã gửi PDF đến trình xem của hệ điều hành.")
                : handoffDenied ? "Phiên hoặc quyền đọc đã thay đổi. Hãy mở lại bản xem trước."
                : "Không mở được trình xem PDF. Có thể lưu tệp và mở bằng trình xem cục bộ.";
        }
        catch (OperationCanceledException)
        {
            if (!token.IsCancellationRequested)
                _message.Text = "Phiên hoặc quyền đọc đã thay đổi. Hãy mở lại bản xem trước.";
        }
        catch (ClientApiException error)
        {
            _message.Text = error.Failure is ApiFailure.Forbidden or ApiFailure.Unauthorized
                ? "Máy chủ từ chối quyền đọc phiếu."
                : "Không đọc được chi tiết phiếu từ máy chủ.";
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException or ArgumentException
            or InvalidOperationException or NotSupportedException or COMException)
        {
            _message.Text = "Không thể tạo hoặc xuất PDF. Kiểm tra nội dung phiếu hoặc vị trí lưu.";
        }
        finally
        {
            _operation = null;
            if (!token.IsCancellationRequested)
                _save.IsEnabled = _open.IsEnabled = _paper.IsEnabled = _orientation.IsEnabled = true;
        }
    }
}
