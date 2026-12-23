using Avalonia.Controls;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Sessions;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.LiveWall;

/// <summary>
/// The phone's Live Wall tab: one pane at a time, a pill per live session, and a swipe to the next. Only the shown pane has a terminal; leaving a pane
/// or the tab closes it, so nothing streams that nobody sees.
/// </summary>
/// <param name="list">Reads the live sessions.</param>
/// <param name="open">Opens a terminal of one session.</param>
internal sealed class PhoneWallViewModel(Func<CancellationToken, Task<Result<SessionList>>> list, Func<WallTarget, IWallTerminal> open) : ObservableObject, IDisposable
{
    internal const string NoSessions = "No sessions running. Agent sessions on your computer show here as soon as one starts.";

    private IReadOnlyList<SessionRowView> _sessions = [];
    private IWallTerminal? _terminal;
    private string? _selected;
    private string? _openRef;
    private bool _shown;

    /// <summary>Gets one pill per session.</summary>
    public IReadOnlyList<WallPill> Pills { get; private set => Set(ref field, value); } = [];

    /// <summary>Gets the terminal that shows, or null.</summary>
    public Control? Pane { get; private set => Set(ref field, value); }

    /// <summary>Gets the line that says why there is no pane or no fresh list; empty otherwise.</summary>
    public string Message { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The tab came on screen.</summary>
    internal void Show()
    {
        _shown = true;
        Sync();
    }

    /// <summary>The tab left the screen: the terminal closes.</summary>
    internal void Hide()
    {
        _shown = false;
        Sync();
    }

    /// <summary>Reads the sessions again. A failed read keeps what shows.</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the list is in.</returns>
    internal async Task Refresh(CancellationToken cancellationToken)
    {
        var read = await list(cancellationToken).ConfigureAwait(true);
        if (read.IsError)
        {
            Message = "Couldn't read the sessions: " + read.Error.Message;
            return;
        }

        _sessions = read.Value.Sessions;
        Message = _sessions.Count == 0 ? NoSessions : string.Empty;
        if (!_sessions.Any(s => string.Equals(s.Ref, _selected, StringComparison.Ordinal)))
        {
            _selected = _sessions.Count > 0 ? _sessions[0].Ref : null;
        }

        Sync();
    }

    /// <summary>Shows one session's pane.</summary>
    /// <param name="session">The session's ref.</param>
    internal void Select(string session)
    {
        _selected = session;
        Sync();
    }

    /// <summary>A swipe: the next pane, or the one before; it stops at the ends.</summary>
    /// <param name="by">+1 or -1.</param>
    internal void Step(int by)
    {
        var at = _sessions.Select(static s => s.Ref).ToList().IndexOf(_selected ?? string.Empty);
        if (at >= 0)
        {
            Select(_sessions[Math.Clamp(at + by, 0, _sessions.Count - 1)].Ref);
        }
    }

    public void Dispose() => Hide();

    private void Sync()
    {
        Pills = [.. _sessions.Select(s => new WallPill(
            s.Title is { Length: > 0 } title ? title : s.ProviderLabel,
            ToneOf(s.State),
            string.Equals(s.Ref, _selected, StringComparison.Ordinal),
            new PhoneCommand(() => Select(s.Ref))))];

        var wanted = _shown ? _sessions.FirstOrDefault(s => string.Equals(s.Ref, _selected, StringComparison.Ordinal)) : null;
        if (string.Equals(wanted?.Ref, _openRef, StringComparison.Ordinal))
        {
            return;
        }

        _terminal?.Dispose();
        _openRef = wanted?.Ref;
        _terminal = wanted is null ? null : open(new WallTarget(wanted.Provider, wanted.Id));
        Pane = _terminal?.View;
    }

    private static PhoneTone ToneOf(string state) => state switch
    {
        "running" => PhoneTone.Ok,
        "asking" => PhoneTone.Warning,
        _ => PhoneTone.Neutral,
    };
}
