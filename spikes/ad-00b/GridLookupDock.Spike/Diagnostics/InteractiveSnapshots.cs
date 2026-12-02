using System.Diagnostics;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Controls.Presenters;
using Avalonia.Threading;
using Avalonia.VisualTree;
using GridLookupDock.Spike.Editing;
using GridLookupDock.Spike.Views;
using GridLookupDock.Spike.Workspace;

namespace GridLookupDock.Spike.Diagnostics;

// For synthetic interactive sessions. The caller owns a fresh directory per process and
// creates one uniquely named *.request at a time. Its sibling .json is published atomically.
internal sealed class InteractiveSnapshots(Window main, DocumentSession[] documents, Func<WorkspaceLayout> layout)
{
    private sealed record ObjectId(int Value);
    private readonly ConditionalWeakTable<Control, ObjectId> _editorIds = new();
    private readonly object _gridIdentity = NativeLaunch.GridAssemblyIdentity();
    private readonly object _clientIdentity = NativeLaunch.ClientAssemblyIdentity();
    private int _lastId;
    private long _previousEnd, _previousAllocated;
    private string? _previousRequest;

    internal void Observe(string directory)
    {
        if (!Path.IsPathFullyQualified(directory))
            throw new ArgumentException("AD00D_SNAPSHOT_DIR requires an absolute existing directory.");
        var watcher = new FileSystemWatcher(directory, "*.request") { NotifyFilter = NotifyFilters.FileName };
        bool closed = false;
        void Queue(string path) => Dispatcher.UIThread.Post(() =>
        {
            if (!closed) Respond(path);
        }, DispatcherPriority.Background);
        watcher.Created += (_, e) => Queue(e.FullPath);
        watcher.Error += (_, e) => Console.Error.WriteLine(e.GetException());
        main.Opened += (_, _) =>
        {
            watcher.EnableRaisingEvents = true;
            foreach (var request in Directory.EnumerateFiles(directory, "*.request")) Queue(request);
        };
        main.Closed += (_, _) => { closed = true; watcher.Dispose(); };
    }

    private void Respond(string request)
    {
        var end = Stopwatch.GetTimestamp();
        var allocated = GC.GetAllocatedBytesForCurrentThread();
        var response = Path.ChangeExtension(request, ".json");
        if (File.Exists(response)) return;
        var label = Path.GetFileNameWithoutExtension(request);
        try
        {
            object data;
            try
            {
                var windows = (Application.Current?.ApplicationLifetime as IClassicDesktopStyleApplicationLifetime)?.Windows ?? [main];
                var (capturedLayout, layoutError) = CaptureLayout();
                data = new
                {
                    schemaVersion = 1, request = label, Environment.ProcessId, observedUtc = DateTimeOffset.UtcNow,
                    assembly = _gridIdentity, clientAssembly = _clientIdentity,
                    // Includes idle, user input, natural render pumping and dispatch between requests.
                    // Measures only this UI thread's managed allocations. Snapshot and file work are outside the interval.
                    interval = _previousRequest is null ? null : new
                    {
                        previousRequest = _previousRequest, elapsedMs = Stopwatch.GetElapsedTime(_previousEnd, end).TotalMilliseconds,
                        uiAllocatedBytes = allocated - _previousAllocated
                    },
                    layout = capturedLayout,
                    layoutError,
                    documents = documents.Select(doc => new
                    {
                        doc.DocumentId, doc.IsDisposed, count = doc.Lines.Count,
                        lookup = new { doc.Lookup.IsLoading, doc.Lookup.Query, doc.Lookup.Error, resultCount = doc.Lookup.Items.Count },
                        sampleLines = doc.Lines.Take(2).Concat(doc.Lines.TakeLast(2)).Distinct()
                            .Select(line => LineState(doc, line))
                    }),
                    windows = windows.Where(window => window.IsVisible).Select(WindowState)
                };
                File.WriteAllText(response + ".tmp", JsonSerializer.Serialize(data, NativeLaunch.Json).Replace("\r\n", "\n") + "\n");
            }
            catch (Exception error)
            {
                File.WriteAllText(response + ".tmp", JsonSerializer.Serialize(new
                {
                    schemaVersion = 1, request = label, Environment.ProcessId, observedUtc = DateTimeOffset.UtcNow,
                    error = error.ToString()
                }, NativeLaunch.Json).Replace("\r\n", "\n") + "\n");
            }
            File.Move(response + ".tmp", response);
            _previousRequest = label;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            _previousRequest = null;
            Console.Error.WriteLine(error);
        }
        finally
        {
            _previousAllocated = GC.GetAllocatedBytesForCurrentThread();
            _previousEnd = Stopwatch.GetTimestamp();
        }
    }

    private (WorkspaceLayout? Layout, string? Error) CaptureLayout()
    {
        try
        {
            return (layout(), null);
        }
        catch (InvalidOperationException error)
        {
            return (null, error.Message);
        }
    }

    private object WindowState(Window window)
    {
        var handle = window.TryGetPlatformHandle();
        var focused = window.FocusManager?.GetFocusedElement() as Visual;
        return new
        {
            handle = handle?.Handle.ToInt64(), handleType = handle?.HandleDescriptor, window.Title, window.IsActive,
            window.ClientSize, window.Position, window.RenderScaling, theme = window.ActualThemeVariant.ToString(),
            focusType = focused is not null && TopLevel.GetTopLevel(focused) == window ? focused.GetType().Name : null,
            grids = window.GetVisualDescendants().OfType<SalesGridView>().Where(view => view.IsEffectivelyVisible)
                .Select(view => GridState(view, window))
        };
    }

    private object GridState(SalesGridView view, Window window)
    {
        var grid = view.Grid;
        var document = documents.Single(doc => ReferenceEquals(doc.Lines, grid.ItemsSource));
        var metrics = new GridProbe(grid, document.Lines).Snapshot(out var control);
        var box = control as TextBox;
        var presenter = box?.GetVisualDescendants().OfType<TextPresenter>().FirstOrDefault();
        var scroll = grid.GetVisualDescendants().OfType<ScrollViewer>()
            .Single(s => s.Name == "PART_ScrollViewer" && s.TemplatedParent == grid);
        var error = view.FindControl<TextBlock>("CellError");
        return new
        {
            document.DocumentId, culture = document.Lines.FirstOrDefault()?.Culture.Name, metrics,
            bounds = BoundsInWindow(grid, window), scroll = new { scroll.Offset, scroll.Viewport, scroll.Extent },
            currentColumn = grid.CurrentColumn?.DisplayIndex,
            selectedLine = grid.SelectedItem is SalesLineVm selected ? LineState(document, selected) : null,
            inlineLookup = view.ActiveProductEdit is { } productEdit ? new
            {
                productEdit.LineId, productEdit.PendingText, productEdit.IsPopupOpen, productEdit.IsLoading,
                productEdit.Highlighted, productEdit.Candidate, productEdit.Error, productEdit.Items
            } : null,
            validation = error is { IsEffectivelyVisible: true } ? error.Text : null,
            editor = control is null ? null : new
            {
                objectId = _editorIds.GetValue(control, _ => new ObjectId(++_lastId)).Value,
                type = control.GetType().Name, focused = control.IsKeyboardFocusWithin,
                bounds = BoundsInWindow(control, window), control.IsEffectivelyVisible,
                text = box?.Text, caretIndex = box?.CaretIndex, selectionStart = box?.SelectionStart, selectionEnd = box?.SelectionEnd,
                preeditText = presenter?.PreeditText, preeditCaret = presenter?.PreeditTextCursorPosition,
                line = control.DataContext is SalesLineVm edited ? LineState(document, edited) : null
            }
        };
    }

    private static object LineState(DocumentSession doc, SalesLineVm line) => new
    {
        index = doc.Lines.IndexOf(line), line.LineId, line.SaleLineId, line.ProductId, line.ProductCode,
        line.ProductName, line.ProductText, line.Unit, line.Gift, line.Qty, line.UnitPrice
    };

    private static object? BoundsInWindow(Control control, Window window) =>
        control.TranslatePoint(default, window) is { } origin
            ? new { origin.X, origin.Y, control.Bounds.Width, control.Bounds.Height } : null;
}
