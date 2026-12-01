using Aw.Kernel;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Context.Whole;

/// <summary>
/// The whole map's side panel for the node a click pinned: its kind and title, where it came from (with a link when one is served), a short
/// description, and its links grouped by band. Source and description are optional; when the control plane does not serve them nothing shows.
/// </summary>
internal sealed partial class NodePanelViewModel : ObservableObject
{
    private readonly Func<string, (string Label, string Kind)?> _lookup;
    private readonly Action<string> _jump;
    private int _version;
    private Uri? _link;
    private readonly LinkLaunch _launch;
    private string? _localPath;

    internal NodePanelViewModel(Func<string, (string Label, string Kind)?> lookup, Action<string> jump)
    {
        (_lookup, _jump) = (lookup, jump);
        _launch = new LinkLaunch(() => Launcher);
        _launch.Forward(OnChanged);
    }

    /// <summary>Reads a node; null while the page has no connection. Set by the page.</summary>
    internal Func<string, CancellationToken, Task<Result<NodeView>?>>? Loader { get; set; }

    /// <summary>Opens a link; set by the page.</summary>
    internal ILauncher Launcher { get; set; } = NullLauncher.Instance;

    /// <summary>Copies the file's path; set by the page.</summary>
    internal IClipboard? Clipboard { get; set; }

    /// <summary>Gets the copy-path button's words.</summary>
    public string CopyPathText { get; } = Labels.ContextInspCopyPath;

    /// <summary>Copies the source's file path (#3715).</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>When the clipboard answered.</returns>
    internal async Task CopyPath(CancellationToken cancellationToken = default)
    {
        if (_localPath is { Length: > 0 } path && Clipboard is { } clipboard)
        {
            var copied = await clipboard.SetText(path, cancellationToken).ConfigureAwait(true);
            _launch.Record(copied, Labels.ContextNodePanelCopyPathFailed(path));
        }
    }

    /// <summary>Opens the source's web link only (the "Open source" button).</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>When the system answered.</returns>
    internal async Task OpenLink(CancellationToken cancellationToken = default)
    {
        if (_link is { } link)
        {
            _ = await _launch.Open(link, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>Gets a value indicating whether the panel shows.</summary>
    public bool IsOpen { get; private set; }

    /// <summary>Gets a value indicating whether the read is in flight.</summary>
    public bool IsLoading { get; private set; }

    /// <summary>Gets a value indicating whether the read failed.</summary>
    public bool IsFailed { get; private set; }

    /// <summary>Gets a value indicating whether Retry shows: the read failed and none is in flight.</summary>
    public bool CanRetry => IsFailed && !IsLoading && Key is not null;

    /// <summary>Gets the Retry button's words.</summary>
    public string RetryText { get; } = Labels.ContextWholeRetry;

    /// <summary>Reads the same node again (the Retry button on a failed panel).</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the panel shows the answer or the failure.</returns>
    internal Task Retry(CancellationToken cancellationToken = default) => CanRetry && Key is { } key ? Open(key, cancellationToken) : Task.CompletedTask;

    /// <summary>Gets the key of the node the panel is about; null when closed.</summary>
    internal string? Key { get; private set; }

    /// <summary>Gets the node's kind, as served; empty until read.</summary>
    public string Kind { get; private set; } = string.Empty;

    /// <summary>Gets the node's label; empty until read.</summary>
    public string Title { get; private set; } = string.Empty;

    /// <summary>Gets the source line ("ticket: LIN-12"); empty when none is served.</summary>
    public string SourceText { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether a source is served.</summary>
    public bool HasSource => SourceText.Length > 0;

    /// <summary>Gets a value indicating whether the source has a link to open.</summary>
    public bool HasLink => _link is not null;

    /// <summary>Gets a value indicating whether the node has a source but nothing to open (said out loud, never hidden).</summary>
    public bool HasNoLink => HasSource && !HasLink && !HasOpenFile;

    /// <summary>Gets a value indicating whether the source is a file on this machine that the panel can open.</summary>
    public bool HasOpenFile => _localPath is { Length: > 0 };

    /// <summary>Gets the line shown when the source has no link.</summary>
    public string NoLinkText { get; } = Labels.ContextNodePanelNoLink;

    /// <summary>Gets the open-source button's accessible name, by the source's kind.</summary>
    public string OpenSourceName { get; private set; } = Labels.ContextNodePanelOpenSourceName(place: null, string.Empty);

    /// <summary>Gets the short description; empty when none is served.</summary>
    public string Description { get; private set; } = string.Empty;

    /// <summary>Gets a value indicating whether a description is served.</summary>
    public bool HasDescription => Description.Length > 0;

    /// <summary>Gets the links, grouped by band; empty bands are left out.</summary>
    public IReadOnlyList<NodeEdgeGroupViewModel> Groups { get; private set; } = [];

    /// <summary>Gets a value indicating whether the node has any link.</summary>
    public bool HasGroups => Groups.Count > 0;

    /// <summary>Gets the panel's name.</summary>
    public string PanelName { get; } = Labels.ContextNodePanelName;

    /// <summary>Gets the close button's words.</summary>
    public string CloseText { get; } = Labels.ContextNodePanelClose;

    /// <summary>Gets the loading line.</summary>
    public string LoadingText { get; } = Labels.ContextNodePanelLoading;

    /// <summary>Gets the failure line.</summary>
    public string FailedText { get; } = Labels.ContextNodePanelFailed;

    /// <summary>Gets the heading over the links.</summary>
    public string LinksText { get; } = Labels.ContextNodePanelLinks;

    /// <summary>Gets the open-source button's words.</summary>
    public string OpenSourceText { get; private set; } = Labels.ContextNodePanelOpenSource;

    /// <summary>Opens the panel on a node and reads it.</summary>
    /// <param name="key">The node's key.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the panel shows the answer or the failure.</returns>
    internal Task Open(string key, CancellationToken cancellationToken = default) => Reading = Read(key, cancellationToken);

    /// <summary>Gets the latest read, for a caller that wants to wait for it.</summary>
    internal Task Reading { get; private set; } = Task.CompletedTask;

    private async Task Read(string key, CancellationToken cancellationToken)
    {
        var version = ++_version;
        var known = _lookup(key);
        (Key, IsOpen, IsLoading, IsFailed) = (key, true, true, false);
        Clear();
        (Kind, Title) = known is { } k ? (k.Kind, k.Label) : (KindOf(key), key);
        Changed();
        Result<NodeView>? answer;
        try
        {
            answer = Loader is { } load ? await load(key, cancellationToken).ConfigureAwait(true) : null;
        }
        catch (OperationCanceledException)
        {
            return;
        }

        if (version != _version)
        {
            return;   // another node was opened, or the panel closed
        }

        if (answer is { IsSuccess: true } ok)
        {
            Fill(ok.Value);
            Changed();
            await ReadSections(ok.Value, version, cancellationToken).ConfigureAwait(true);
            return;
        }

        (IsLoading, IsFailed) = (false, true);
        Changed();
    }

    /// <summary>Closes the panel (the close button, Esc).</summary>
    /// <returns>True when it was open.</returns>
    internal bool Close()
    {
        if (!IsOpen)
        {
            return false;
        }

        _version++;   // a read still in flight is stale now
        (Key, IsOpen, IsLoading, IsFailed) = (null, false, false, false);
        Clear();
        Changed();
        return true;
    }

    /// <summary>True when the system refused to open the source's link, until the next press succeeds or another node opens.</summary>
    public bool LaunchFailed => _launch.Failed;

    /// <summary>The short line shown when the launch failed: "Couldn't open the link" and the link to copy.</summary>
    public string LaunchFailedText => _launch.FailedText;

    /// <summary>Gets a value indicating whether "Try again" shows: the last link or file launch was refused.</summary>
    public bool CanRetryLaunch => _launch.CanRetry;

    /// <summary>Gets the launch Try again button's words.</summary>
    public string LaunchRetryText { get; } = Labels.TryAgain;

    /// <summary>Makes the refused link or file launch again.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>When the system answered.</returns>
    internal Task RetryLaunch(CancellationToken cancellationToken = default) => _launch.Retry(cancellationToken);

    /// <summary>Gets the open-file button's words.</summary>
    public string OpenFileText { get; } = Labels.ContextNodePanelOpenFile;

    /// <summary>Gets the open-file button's accessible name.</summary>
    public string OpenFileName { get; } = Labels.ContextNodePanelOpenFileName;

    /// <summary>Opens the source's file on this machine with the system's default app.</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>When the system answered.</returns>
    internal async Task OpenLocalFile(CancellationToken cancellationToken = default)
    {
        if (_localPath is { Length: > 0 } path)
        {
            _ = await _launch.OpenPath(path, cancellationToken).ConfigureAwait(true);
        }
    }

    /// <summary>Opens the source (Enter): the file on this machine when the node has one, else the link in the system's browser. The "Open source" button opens the link only (<see cref="OpenLink"/>).</summary>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>When the system answered.</returns>
    internal async Task OpenSource(CancellationToken cancellationToken = default)
    {
        if (HasOpenFile)
        {
            await OpenLocalFile(cancellationToken).ConfigureAwait(true);
        }
        else
        {
            await OpenLink(cancellationToken).ConfigureAwait(true);
        }
    }

    private static string KindOf(string key) => key.IndexOf(':', StringComparison.Ordinal) is var i and > 0 ? key[..i] : string.Empty;

    private void Clear()
    {
        (Kind, Title, SourceText, Description, _link, _localPath) = (string.Empty, string.Empty, string.Empty, string.Empty, null, null);
        (Groups, Sections) = ([], []);
        _launch.Reset();
    }

    private void Fill(NodeView view)
    {
        var node = view.Node;
        (IsLoading, IsFailed) = (false, false);
        (Kind, Title) = (node.Kind, node.Label);
        Description = node.Description?.Trim() ?? string.Empty;
        if (node.Source is { } source)
        {
            var text = string.IsNullOrWhiteSpace(source.Title) ? source.Ref : source.Title;
            SourceText = Labels.ContextNodePanelSource(source.Kind, text);
            _link = LinkOf(source.Url);
            _localPath = source.Path;
            var place = Labels.ContextNodePanelPlace(_link);
            (OpenSourceText, OpenSourceName) = (Labels.ContextNodePanelOpenSourceText(place), Labels.ContextNodePanelOpenSourceName(place, source.Kind));
        }

        var covered = IsAction(node.Kind) || NodePageKinds.IsPage(view);   // the sections already list these edges: the groups keep the rest
        bool Kept(NodeEdge e) => !covered || !_sectionEdgeTypes.Contains(e.Type);
        var rows = view.Out.Where(Kept).Select(e => Row(e.To, e, outgoing: true)).Concat(view.In.Where(Kept).Select(e => Row(e.From, e, outgoing: false)));
        Groups =
        [
            .. rows.GroupBy(r => r.Band)
                .OrderBy(g => g.Key)
                .Select(g => new NodeEdgeGroupViewModel(NodeBands.Title(g.Key), [.. g.Select(r => r.Row)])),
        ];
    }

    private (WholeBand Band, NodeEdgeRowViewModel Row) Row(string other, NodeEdge edge, bool outgoing)
    {
        var known = _lookup(other);
        var kind = edge.OtherKind ?? known?.Kind ?? KindOf(other);
        var label = edge.OtherLabel ?? known?.Label ?? other;
        return (NodeBands.Of(kind), new NodeEdgeRowViewModel(other, Labels.ContextNodePanelEdge(label, edge.Type, outgoing), label, kind, _jump));
    }

    // Only a web link is opened; any other scheme is shown as the plain reference.
    private static Uri? LinkOf(string? url) =>
        Uri.TryCreate(url, UriKind.Absolute, out var uri) && (string.Equals(uri.Scheme, Uri.UriSchemeHttps, StringComparison.Ordinal) || string.Equals(uri.Scheme, Uri.UriSchemeHttp, StringComparison.Ordinal)) ? uri : null;

    private void Changed()
    {
        foreach (var name in (string[])[nameof(IsOpen), nameof(IsLoading), nameof(IsFailed), nameof(CanRetry), nameof(Kind), nameof(Title), nameof(SourceText), nameof(HasSource), nameof(HasLink), nameof(HasNoLink), nameof(HasOpenFile), nameof(CopyPathText), nameof(OpenSourceName), nameof(OpenSourceText), nameof(LaunchFailed), nameof(LaunchFailedText), nameof(Description), nameof(HasDescription), nameof(Groups), nameof(HasGroups), nameof(Sections), nameof(HasSections)])
        {
            OnChanged(name);
        }
    }
}
