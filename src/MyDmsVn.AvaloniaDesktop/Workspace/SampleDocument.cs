using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Data;
using Avalonia.Media;
using Avalonia.Layout;
using Avalonia.Input;
using MyDmsVn.AvaloniaDesktop.Features.Shared;
using MyDmsVn.AvaloniaDesktop.Shell;
using MyDmsVn.Client.Core.Drafts;

namespace MyDmsVn.AvaloniaDesktop.Workspace;

internal sealed class SampleDocument : WorkspaceTab
{
    public SampleDocument(string id, string title, Action<SampleDocument> toggleFloating, ILocalDraftStore store, UnsavedDrafts unsaved)
        : base(id, title)
    {
        CanClose = true;
        CanFloat = true;
        Editor = new SampleEditorViewModel(store, id, unsaved: unsaved);
        Input = new TextBox
        {
            Name = "SampleInput",
            PlaceholderText = ShellText.Get("SampleInput"),
            AcceptsReturn = true,
            TextWrapping = TextWrapping.Wrap,
            MinHeight = 120,
        };
        AutomationProperties.SetName(Input, ShellText.Get("SampleInput"));
        Input.Bind(TextBox.TextProperty, new Binding(nameof(SampleEditorViewModel.Text))
        {
            Source = Editor,
            Mode = BindingMode.TwoWay,
        });
        Input.Bind(InputElement.IsEnabledProperty, BindEditor(nameof(SampleEditorViewModel.CanEdit)));
        Toggle = new Button();
        Toggle.Click += (_, _) => toggleFloating(this);
        UpdatePlacement(floating: false);
        var dirty = new TextBlock { Text = ShellText.Get("Unsaved") };
        dirty.Bind(Visual.IsVisibleProperty, BindEditor(nameof(SampleEditorViewModel.IsDirty)));
        var status = new TextBlock { Name = "DraftStatus", TextWrapping = TextWrapping.Wrap };
        status.Bind(TextBlock.TextProperty, BindEditor(nameof(SampleEditorViewModel.DraftStatus)));
        var save = AddDraftAction("SaveDraft", nameof(SampleEditorViewModel.CanRequestSave), SaveDraftAsync);
        var restore = AddDraftAction("RestoreDraft", nameof(SampleEditorViewModel.CanRestore), RestoreDraftAsync);
        var delete = AddDraftAction("DeleteDraft", nameof(SampleEditorViewModel.CanDelete), DeleteDraftAsync);

        ContentPanel.Children.Add(new TextBlock { Text = ShellText.Get("SampleDescription"), TextWrapping = TextWrapping.Wrap });
        ContentPanel.Children.Add(Input);
        ContentPanel.Children.Add(dirty);
        ContentPanel.Children.Add(status);
        ContentPanel.Children.Add(new WrapPanel
        {
            ItemSpacing = 8,
            LineSpacing = 8,
            Orientation = Orientation.Horizontal,
            Children = { save, restore, delete },
        });
        ContentPanel.Children.Add(Toggle);
    }

    public SampleEditorViewModel Editor { get; }
    public TextBox Input { get; }
    private Button Toggle { get; }
    private object _scopeStamp = new();
    internal Task DraftReady { get; private set; } = Task.CompletedTask;

    public void SetDraftScope(DraftScope? scope)
    {
        _scopeStamp = new object();
        DraftReady = Editor.SetScopeAsync(scope);
        ClearEditHistory();
    }

    private Binding BindEditor(string property) => new(property) { Source = Editor };

    private Button AddDraftAction(string label, string enabledProperty, Func<Task> execute)
    {
        var button = new Button { Name = label, Content = ShellText.Get(label) };
        button.Bind(InputElement.IsEnabledProperty, BindEditor(enabledProperty));
        button.Click += async (_, _) => await execute();
        return button;
    }

    private async Task SaveDraftAsync()
    {
        bool replace = Editor.CanReplaceSavedDraft;
        if (!replace || await ConfirmDraftActionAsync("SaveDraft", "ReplaceDraftQuestion"))
            await Editor.SaveAsync(replace);
    }

    private async Task RestoreDraftAsync()
    {
        if (!Editor.IsDirty || await ConfirmDraftActionAsync("RestoreDraft", "RestoreDraftQuestion"))
        {
            await Editor.RestoreAsync();
            ClearEditHistory();
        }
    }

    private async Task DeleteDraftAsync()
    {
        if (await ConfirmDraftActionAsync("DeleteDraft", "DeleteDraftQuestion") && await Editor.DeleteAsync())
            ClearEditHistory();
    }

    private void ClearEditHistory()
    {
        Input.IsUndoEnabled = false;
        Input.ClearSelection();
        Input.IsUndoEnabled = true;
    }

    private async Task<bool> ConfirmDraftActionAsync(string action, string question)
    {
        if (TopLevel.GetTopLevel(View) is not Window owner)
            return false;
        var scope = _scopeStamp;
        return await new DiscardDialog(action, question, action).ShowDialog<bool>(owner) &&
            ReferenceEquals(_scopeStamp, scope) && !Editor.IsDisposed;
    }

    public void UpdatePlacement(bool floating) =>
        Toggle.Content = ShellText.Get(floating ? "Redock" : "Float");
}
