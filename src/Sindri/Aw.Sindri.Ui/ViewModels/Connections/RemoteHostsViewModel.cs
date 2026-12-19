using System.Collections.ObjectModel;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Connections;

/// <summary>
/// The Connections page's Remote hosts section: one row per ssh host with its state, the add box with the ssh config's names, and the row actions
/// (Connect, Disconnect, Use this host, Forget). It talks to <see cref="IRemoteHosts"/> only and never sees a pair code or a token. Which host the app
/// shows is the shell's preference: the section asks to change it (<c>useHost</c>) and is told the result (<see cref="SetCurrent"/>).
/// </summary>
internal sealed partial class RemoteHostsViewModel : ObservableObject, IDisposable
{
    private readonly IRemoteHosts? _hosts;
    private readonly Action<string?> _useHost;
    private readonly UiContext _ui = new();
    private readonly Dictionary<string, RemoteHostRowViewModel> _byHost = new(StringComparer.Ordinal);
    private string? _current;

    /// <summary>The section over its port.</summary>
    /// <param name="hosts">The port; null when the head has no way to connect.</param>
    /// <param name="useHost">Points the app at a host, or at this computer with null (the shell stores the preference and tells the section back).</param>
    internal RemoteHostsViewModel(IRemoteHosts? hosts, Action<string?> useHost)
    {
        (_hosts, _useHost) = (hosts, useHost);
        Rows.CollectionChanged += (_, _) =>
        {
            OnChanged(nameof(IsEmpty));
            OnChanged(nameof(ShowsEmpty));
        };
        Suggestions.CollectionChanged += (_, _) => OnChanged(nameof(HasSuggestions));
        if (hosts is not null)
        {
            hosts.Changed += OnKeeperLine;
        }
    }

    /// <summary>The section's copy.</summary>
    public RemoteHostsText Text { get; } = RemoteHostsText.Instance;

    /// <summary>The section's title.</summary>
#pragma warning disable CA1822, MA0041 // a fixed word is a property because the view binds it
    public string Title => Labels.RemoteHostsTitle;

    /// <summary>The line shown with no host.</summary>
    public string EmptyText => Labels.RemoteHostsEmpty;
#pragma warning restore CA1822, MA0041

    /// <summary>One row per host.</summary>
    public ObservableCollection<RemoteHostRowViewModel> Rows { get; } = [];

    /// <summary>The ssh config names not added yet, for the add box's pick list.</summary>
    public ObservableCollection<string> Suggestions { get; } = [];

    /// <summary>True when the pick list has a name.</summary>
    public bool HasSuggestions => Suggestions.Count > 0;

    /// <summary>True when there is no row.</summary>
    public bool IsEmpty => Rows.Count == 0;

    /// <summary>True when the empty line shows: no row, and nothing says why.</summary>
    public bool ShowsEmpty => IsEmpty && !Unavailable && !HasUnreadable;

    /// <summary>True when the head has no way to connect.</summary>
    public bool Unavailable => _hosts is null;

    /// <summary>The line when the head has no way to connect.</summary>
#pragma warning disable CA1822, MA0041
    public string UnavailableText => Labels.RemoteHostsUnavailable;
#pragma warning restore CA1822, MA0041

    /// <summary>The line when the list can't be read; empty otherwise.</summary>
    public string UnreadableText
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasUnreadable));
            OnChanged(nameof(ShowsEmpty));
        }
    } = string.Empty;

    /// <summary>True when the list can't be read.</summary>
    public bool HasUnreadable => UnreadableText.Length > 0;

    /// <summary>What the person typed in the add box.</summary>
    public string HostText
    {
        get;
        set
        {
            Set(ref field, value ?? string.Empty);
            OnChanged(nameof(CanAdd));
            AddError = string.Empty;
        }
    } = string.Empty;

    /// <summary>The name picked from the ssh config list; picking one fills the add box.</summary>
    public string? PickedSuggestion
    {
        get;
        set
        {
            field = value;
            if (value is { Length: > 0 })
            {
                HostText = value;
            }

            OnChanged(nameof(PickedSuggestion));
        }
    }

    /// <summary>True when the Add button applies: something is typed and no add runs.</summary>
    public bool CanAdd => !IsAdding && HostText.Trim().Length > 0;

    /// <summary>True while an add runs.</summary>
    public bool IsAdding
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(CanAdd));
        }
    }

    /// <summary>Why the add was refused; empty otherwise.</summary>
    public string AddError
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(HasAddError));
        }
    } = string.Empty;

    /// <summary>True when the add was refused.</summary>
    public bool HasAddError => AddError.Length > 0;

    /// <summary>Reads the hosts and the ssh config's names: the section does it when the page opens.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>A task that completes when the rows are updated.</returns>
    internal async Task Load(CancellationToken cancellationToken)
    {
        if (_hosts is null)
        {
            return;
        }

        var read = await _hosts.List(cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            UnreadableText = Labels.RemoteHostsUnreadable;
            OnChanged(nameof(ShowsEmpty));
            return;
        }

        UnreadableText = string.Empty;
        Merge(read.Value);
    }

    /// <summary>Adds the typed host: connects it, which also saves it.</summary>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when the row shows the first state after connecting.</returns>
    internal async Task Add(CancellationToken cancellationToken)
    {
        var host = HostText.Trim();
        if (!RemoteHostName.IsValid(host))
        {
            AddError = Labels.RemoteHostInvalid;
            return;
        }

        IsAdding = true;
        try
        {
            await Connect(host, cancellationToken).ConfigureAwait(true);
            HostText = string.Empty;
            PickedSuggestion = null;
        }
        finally
        {
            IsAdding = false;
        }
    }

    /// <summary>Connects a host: its row shows Connecting at once and the first state after it when it arrives.</summary>
    /// <param name="host">The ssh host.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when that state is shown.</returns>
    internal async Task Connect(string host, CancellationToken cancellationToken)
    {
        if (_hosts is null)
        {
            return;
        }

        var row = RowFor(host);
        row.ShowError(string.Empty);
        row.Apply(new RemoteHostRow(host, RemoteHostPhase.Connecting, row.Row.Target, paired: row.Row.Paired));
        row.MarkBusy(busy: true);
        try
        {
            var result = await _hosts.Connect(host, cancellationToken).ConfigureAwait(true);
            if (result.IsSuccess)
            {
                row.Apply(row.Row.WithState(result.Value.Phase, result.Value.LocalPort, result.Value.Code, result.Value.Reason));
            }
            else
            {
                row.Apply(new RemoteHostRow(host, RemoteHostPhase.Disconnected, row.Row.Target, paired: row.Row.Paired));
                row.ShowError(Labels.RemoteHostFailed(result.Error.Message, result.Error.Code));
            }
        }
        finally
        {
            row.MarkBusy(busy: false);
        }
    }

    /// <summary>Stops a host's keeper; with <paramref name="forget"/> the host's pairing leaves this computer and its row goes.</summary>
    /// <param name="row">The host's row.</param>
    /// <param name="forget">True to forget the host.</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>A task that completes when it is done.</returns>
    internal async Task Disconnect(RemoteHostRowViewModel row, bool forget, CancellationToken cancellationToken)
    {
        if (_hosts is null)
        {
            return;
        }

        row.ShowError(string.Empty);
        row.MarkBusy(busy: true);
        try
        {
            var result = await _hosts.Disconnect(row.Host, forget, cancellationToken).ConfigureAwait(true);
            if (result.IsError)
            {
                row.ShowError(Labels.RemoteHostFailed(result.Error.Message, result.Error.Code));
            }
            else if (forget)
            {
                Remove(row);
                if (string.Equals(row.Host, _current, StringComparison.Ordinal))
                {
                    _useHost(null);   // the host in use is gone: the app goes back to this computer
                }
            }
            else
            {
                row.Apply(row.Row.WithState(RemoteHostPhase.Disconnected, localPort: null, code: null, reason: null));
            }
        }
        finally
        {
            row.MarkBusy(busy: false);
        }
    }
}
