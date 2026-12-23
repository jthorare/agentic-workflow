using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Terminal;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>The Live Wall tab: the sessions and the live terminal of the picked one. It streams only while the tab is shown.</summary>
#pragma warning disable CA1001 // why: the tab lives as long as the screen; Show(false) ends the one running stream
internal sealed class WallViewModel : ObservableObject
#pragma warning restore CA1001
{
    private readonly SindriApiClient _api;
    private readonly Func<Uri> _address;
    private readonly ITerminalConnector _connector;
    private IReadOnlyList<SessionRowView> _rows = [];
    private SessionRowView? _picked;
    private CancellationTokenSource? _stream;
    private bool _shown;
    private bool WasRead { get; set; }

    internal WallViewModel(SindriApiClient api, Func<Uri> address, ITerminalConnector connector)
    {
        (_api, _address, _connector) = (api, address, connector);
        Reload = new PhoneCommand(Load);
        Retry = new PhoneCommand(Restart);
    }

    /// <summary>Gets the sessions.</summary>
    public IReadOnlyList<SessionPill> Sessions => [.. _rows.Select(row => new SessionPill(Name(row), row.Ref == _picked?.Ref, new PhoneCommand(() => Pick(row))))];

    /// <summary>Gets a value indicating whether Sindri was read and runs no session.</summary>
    public bool IsEmpty => WasRead && _rows.Count == 0;

    /// <summary>Gets the last picture, or null before the first one of the picked session.</summary>
    internal TerminalGrid? Grid
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets a value indicating whether the picture on screen is the live one.</summary>
    public bool IsLive
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets what to say over the picture, or null while it is live.</summary>
    public string? Status
    {
        get;
        private set => Set(ref field, value);
    }

    /// <summary>Gets a value indicating whether the stream stopped and a tap can try again.</summary>
    public bool CanRetry
    {
        get;
        private set => Set(ref field, value);
    }

    public PhoneCommand Reload { get; }

    public PhoneCommand Retry { get; }

    /// <summary>Gets the running stream; a test waits on it.</summary>
    internal Task Streaming { get; private set; } = Task.CompletedTask;

    internal async Task Load()
    {
        var read = await _api.Sessions(_address(), new SessionQuery(), CancellationToken.None).ConfigureAwait(true);
        if (read.IsError)
        {
            Status = read.Error.Message;
            return;
        }

        (WasRead, _rows) = (true, [.. read.Value.Sessions.Where(static s => s.IdKnown)]);
        OnChanged(nameof(Sessions));
        OnChanged(nameof(IsEmpty));
        if (_picked is null && _rows.Count > 0)
        {
            await Pick(_rows[0]).ConfigureAwait(true);
        }
    }

    /// <summary>The tab came up, or left the screen. Leaving closes the socket; the old picture is not shown as live.</summary>
    internal void Show(bool on)
    {
        if (on == _shown)
        {
            return;
        }

        _shown = on;
        _ = Restart();
    }

    private Task Pick(SessionRowView row)
    {
        if (row.Ref != _picked?.Ref)
        {
            (_picked, Grid) = (row, null);
            OnChanged(nameof(Sessions));
            _ = Restart();
        }

        return Task.CompletedTask;
    }

    // Ends the running stream and, when the tab shows a session, starts one.
    private Task Restart()
    {
        _ = _stream?.CancelAsync();
        _stream = null;
        (IsLive, CanRetry) = (false, false);
        if (_shown && _picked is { } row)
        {
            _stream = new CancellationTokenSource();
            Streaming = Stream(row, _stream);
        }

        return Task.CompletedTask;
    }

    private async Task Stream(SessionRowView row, CancellationTokenSource ends)
    {
        Status = "Connecting…";
        try
        {
            // why: the size of a hello resizes nothing; no `size` message is ever sent
            var open = new TerminalOpen(_address(), row.Provider, row.Id, 80, 24);
            var end = await LiveStream.Run(_connector, open, Draw, () => Stale(ends), ends.Token).ConfigureAwait(true);
            if (ReferenceEquals(ends, _stream))
            {
                (Status, CanRetry) = (Words(end), end != LiveEnd.AccessEnded);
            }
        }
        catch (OperationCanceledException)
        {
            // the view was closed or switched
        }
        finally
        {
            ends.Dispose();
        }

        void Draw(TerminalGrid grid) => (Grid, IsLive, Status) = (grid, true, null);
    }

    private void Stale(CancellationTokenSource ends)
    {
        if (ReferenceEquals(ends, _stream))
        {
            (IsLive, Status) = (false, "Connecting…");
        }
    }

    private static string Name(SessionRowView row) => row.Title ?? row.ProviderLabel;

    private static string Words(LiveEnd end) => end switch
    {
        LiveEnd.Gone => "This session ended.",
        LiveEnd.NoTerminal => "This session has no terminal to show.",
        LiveEnd.AccessEnded => "This phone's access ended. Pair it again on the computer.",
        LiveEnd.RemoteOff => "Remote access is off on the computer.",
        LiveEnd.TooMany => "The computer has too many terminals open. Close one there.",
        LiveEnd.Dropped => "The live view stopped.",
        _ => "The live view stopped.",
    };
}
