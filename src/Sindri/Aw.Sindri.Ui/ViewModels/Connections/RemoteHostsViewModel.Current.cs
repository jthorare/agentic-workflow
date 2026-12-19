using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Connections;

/// <summary>The Remote hosts section (<see cref="RemoteHostsViewModel"/>, continued): which host the app shows, the keeper's lines and the rows kept by host.</summary>
internal sealed partial class RemoteHostsViewModel
{
    /// <summary>The host the app shows, or null for this computer.</summary>
    public string? CurrentHost => _current;

    /// <summary>True while the app shows a remote host.</summary>
    public bool ShowsRemote => _current is not null;

    /// <summary>"This app is showing box."; empty on this computer.</summary>
    public string ShowingText => _current is { } host ? Labels.RemoteHostShowing(host) : string.Empty;

    /// <summary>The Use this computer button's accessible name.</summary>
    public string UseThisComputerName => Labels.RemoteHostUseThisComputer;

    /// <summary>Asks to point the app at a host.</summary>
    /// <param name="host">The ssh host.</param>
    internal void UseHost(string host) => _useHost(host);

    /// <summary>Asks to point the app back at this computer.</summary>
    internal void UseThisComputer() => _useHost(null);

    /// <summary>Records which host the app shows (the shell stored the preference).</summary>
    /// <param name="host">The ssh host, or null for this computer.</param>
    internal void SetCurrent(string? host)
    {
        _current = host;
        foreach (var row in _byHost.Values)
        {
            row.MarkInUse(string.Equals(row.Host, host, StringComparison.Ordinal));
        }

        OnChanged(nameof(CurrentHost));
        OnChanged(nameof(ShowsRemote));
        OnChanged(nameof(ShowingText));
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_hosts is not null)
        {
            _hosts.Changed -= OnKeeperLine;
        }
    }

    // A keeper this app started printed a line (any thread): the row of that host takes the new state; a host with no row (forgotten) is ignored.
    private void OnKeeperLine(object? sender, RemoteHostChangedEventArgs e) => _ui.PostOrInline(() =>
    {
        if (_byHost.TryGetValue(e.Row.Host, out var row))
        {
            row.Apply(row.Row.WithState(e.Row.Phase, e.Row.LocalPort, e.Row.Code, e.Row.Reason));
        }
    });

    private RemoteHostRowViewModel RowFor(string host)
    {
        if (_byHost.TryGetValue(host, out var row))
        {
            return row;
        }

        row = new RemoteHostRowViewModel(new RemoteHostRow(host, RemoteHostPhase.Disconnected), this);
        row.MarkInUse(string.Equals(host, _current, StringComparison.Ordinal));
        _byHost[host] = row;
        Rows.Add(row);
        return row;
    }

    private void Remove(RemoteHostRowViewModel row)
    {
        _ = _byHost.Remove(row.Host);
        _ = Rows.Remove(row);
    }

    // The list keeps a row by its host: a row that is working keeps what it shows, and a host that left the list leaves unless it is working.
    private void Merge(RemoteHostList list)
    {
        foreach (var host in list.Hosts)
        {
            var row = RowFor(host.Host);
            if (!row.IsBusy)
            {
                row.Apply(host);
            }
        }

        var listed = list.Hosts.Select(static h => h.Host).ToHashSet(StringComparer.Ordinal);
        foreach (var gone in _byHost.Values.Where(r => !listed.Contains(r.Host) && !r.IsBusy).ToList())
        {
            Remove(gone);
        }

        Suggestions.Clear();
        foreach (var name in list.Suggestions.Where(s => !_byHost.ContainsKey(s)))
        {
            Suggestions.Add(name);
        }
    }
}
