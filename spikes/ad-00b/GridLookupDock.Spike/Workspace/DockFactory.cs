using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Dock.Avalonia.Controls;
using Dock.Model.Controls;
using Dock.Model.Core;
using Dock.Model.Mvvm;
using Dock.Model.Mvvm.Controls;

namespace GridLookupDock.Spike.Workspace;

// Persist only the structure supported by this spike: home tabs and individually floated documents.
public sealed record WorkspaceLayout(Guid[] HomeTabs, Guid? ActiveHomeTab, Guid[] FloatingDocuments);

public sealed class SessionDocument(DocumentSession session, Func<DocumentSession, Control> createView)
    : Document, IRecyclingDataTemplate
{
    public DocumentSession Session { get; } = session;

    // A view belongs to its document, including when Dock reparents it into another host.
    private Control? _view;
    public Control Build(object? data) => _view ??= createView(Session);
    public Control Build(object? data, Control? existing) => Build(data);
    public bool Match(object? data) => ReferenceEquals(data, this);
}

public sealed class DockFactory(Func<DocumentSession, Control> createView) : Factory
{
    private IRootDock? _workspace;
    private readonly Dictionary<Guid, SessionDocument> _documents = [];
    public IReadOnlyDictionary<Guid, SessionDocument> Documents => _documents;

    public SessionDocument CreateDocument(DocumentSession session)
    {
        ObjectDisposedException.ThrowIf(session.IsDisposed, session);
        var document = new SessionDocument(session, createView)
        {
            Id = session.DocumentId.ToString("D"),
            Title = $"Phiếu bán {_documents.Count + 1}",
            CanFloat = true,
            CanClose = true
        };
        _documents.Add(session.DocumentId, document);
        return document;
    }

    public IRootDock CreateWorkspace(params DocumentSession[] sessions)
    {
        if (sessions.Length == 0 || _workspace is not null)
            throw new InvalidOperationException("Create one workspace per factory, with at least one document.");
        var home = new DocumentDock { Id = "sales-tabs", IsCollapsable = false, CanCloseLastDockable = true };
        var tabs = sessions.Select(CreateDocument).ToArray();
        home.VisibleDockables = CreateList<IDockable>(tabs);
        home.ActiveDockable = tabs[0];
        var root = CreateRootDock();
        root.Id = "sales-workspace";
        root.IsCollapsable = false;
        root.VisibleDockables = CreateList<IDockable>(home);
        root.ActiveDockable = home;
        DefaultHostWindowLocator = () => new HostWindow();
        _workspace = root;
        InitLayout(root);
        return root;
    }

    public WorkspaceLayout CaptureLayout(IRootDock root) => ReadLayout(root, out _);

    private WorkspaceLayout ReadLayout(IRootDock root, out IDocumentDock home)
    {
        const string unsupported = "Only home tabs and individual floating documents can be captured or restored.";
        if (root != _workspace ||
            root.VisibleDockables is not [IDocumentDock { Id: "sales-tabs", VisibleDockables: { } homeTabs } homePane])
            throw new InvalidOperationException(unsupported);
        home = homePane;

        Guid ReadDocument(IDockable item)
        {
            if (item is not SessionDocument document ||
                _documents.GetValueOrDefault(document.Session.DocumentId) != document)
                throw new InvalidOperationException(unsupported);
            return document.Session.DocumentId;
        }

        var tabs = homeTabs.Select(ReadDocument).ToArray();
        var floating = new List<Guid>();
        foreach (var window in root.Windows ?? [])
        {
            if (window.Layout is not { } windowRoot || windowRoot.Windows is { Count: > 0 } ||
                windowRoot.VisibleDockables is not [IDocumentDock { VisibleDockables: [var item] }])
                throw new InvalidOperationException(unsupported);
            floating.Add(ReadDocument(item));
        }

        var layout = new WorkspaceLayout(tabs, (home.ActiveDockable as SessionDocument)?.Session.DocumentId,
            floating.ToArray());
        ValidateDocumentIds(layout);
        return layout;
    }

    private void ValidateDocumentIds(WorkspaceLayout layout)
    {
        if (layout.HomeTabs is null || layout.FloatingDocuments is null ||
            layout.HomeTabs.Length + layout.FloatingDocuments.Length != _documents.Count ||
            !_documents.Keys.ToHashSet().SetEquals(layout.HomeTabs.Concat(layout.FloatingDocuments)) ||
            (layout.ActiveHomeTab is { } active && !layout.HomeTabs.Contains(active)))
            throw new InvalidOperationException("The layout must refer to exactly the current open documents.");
    }

    public void RestoreLayout(IRootDock root, WorkspaceLayout layout)
    {
        ValidateDocumentIds(layout);
        ReadLayout(root, out var home);
        for (int i = 0; i < layout.HomeTabs.Length; i++)
        {
            var document = _documents[layout.HomeTabs[i]];
            if (document.Owner is IDock source && source != home)
                MoveDockable(source, home, document, null);
            if (home.VisibleDockables![i] != document)
                MoveDockable(home, document, home.VisibleDockables[i]);
        }

        foreach (var id in layout.FloatingDocuments)
        {
            var document = _documents[id];
            if (document.Owner == home)
                FloatDockable(document);
        }
        if (layout.ActiveHomeTab is { } activeId)
            SetActiveDockable(_documents[activeId]);
        else
            home.ActiveDockable = null;
    }

    public override void OnDockableClosed(IDockable? dockable)
    {
        if (dockable is SessionDocument document && _documents.Remove(document.Session.DocumentId))
            document.Session.Dispose();
        base.OnDockableClosed(dockable);
    }
}
