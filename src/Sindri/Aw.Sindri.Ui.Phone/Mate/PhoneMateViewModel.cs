using Avalonia.Controls;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Mate;

/// <summary>
/// Where the Mate stands: its terminal while it runs, and Start or Restart. Both ask "are you sure" first. The terminal
/// streams only while the tab shows and wants it; what was last drawn stays on screen, under the dimming of a lost link.
/// </summary>
internal sealed class PhoneMateViewModel : ObservableObject, IPhoneTab, IDisposable
{
    // the server's code for "Rex or tmux didn't answer, so nothing was started"
    private const string CantTell = "SND-MATE-008";
    // why: the terminal route finds the Mate by its session name, whatever agent it runs, so this segment is fixed, as in the desktop app
    private const string RouteProvider = "claude-code";

    private readonly Func<CancellationToken, Task<Result<MateStatusView>>> _read;
    private readonly Func<CancellationToken, Task<Result<MateStatusView>>> _restart;
    private readonly Func<CancellationToken, Task<Result<MateStatusView>>> _start;
    private readonly Func<WallTarget, IWallTerminal> _open;

    private IWallTerminal? _terminal;
    private MateStatusView? _status;
    private bool _shown;
    private int _answers;
    private string? _failed;
    private bool _cantTell;
    private bool _unread;

    /// <summary>The tab over its ports.</summary>
    /// <param name="read">Reads where the Mate stands.</param>
    /// <param name="restart">Starts the Mate, or replaces it. Sent once.</param>
    /// <param name="start">Starts the Mate, and leaves one that is there alone. Sent once.</param>
    /// <param name="open">Opens a terminal of one session.</param>
    internal PhoneMateViewModel(
        Func<CancellationToken, Task<Result<MateStatusView>>> read,
        Func<CancellationToken, Task<Result<MateStatusView>>> restart,
        Func<CancellationToken, Task<Result<MateStatusView>>> start,
        Func<WallTarget, IWallTerminal> open)
    {
        (_read, _restart, _start, _open) = (read, restart, start, open);
        Reload = new PhoneCommand(() => Refresh(CancellationToken.None));
        Act = new PhoneCommand(Ask);
        Confirm = new PhoneCommand(() => IsAsking ? Restart() : Task.CompletedTask);
        Keep = new PhoneCommand(() => IsAsking = false);
    }

    /// <summary>The tab of one computer.</summary>
    /// <param name="context">What it is made from.</param>
    /// <returns>The view model.</returns>
    internal static PhoneMateViewModel For(PhoneTabContext context) => new(
        cancellationToken => context.Api.GetMate(context.Address(), cancellationToken),
        cancellationToken => context.Api.RestartMate(context.Address(), cancellationToken),
        cancellationToken => context.Api.StartMate(context.Address(), cancellationToken),
        PhoneTerminal.For(context));

    /// <summary>Gets the terminal's screen, or null before there was one.</summary>
    public Control? Pane { get; private set => Set(ref field, value); }

    /// <summary>Gets the line that says why there is no live terminal; empty otherwise.</summary>
    public string Message { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets the question "are you sure" asks.</summary>
    public string Question => IsStopped ? "Start the Mate?" : "Restart the Mate?";

    /// <summary>Gets what a yes does, in words.</summary>
    public string Consequence => IsStopped
        ? "A new agent session starts on your computer with your full rights."
        : "Its session on your computer is replaced, and what it is doing stops.";

    /// <summary>Gets the yes button's words.</summary>
    public string YesLabel => IsStopped ? "Start" : "Restart";

    /// <summary>Gets the no button's words.</summary>
    public string NoLabel => IsStopped ? "Not now" : "Keep it";

    /// <summary>Gets a value indicating whether the Mate runs and reaches its tools.</summary>
    public bool IsRunning => _status is not null && Is(_status, "running");

    /// <summary>Gets a value indicating whether the Mate is known not to run, so that Start is the thing to do.</summary>
    public bool IsKnownStopped => IsStopped && !_unread && !_cantTell;

    /// <summary>Gets or sets a value indicating whether the terminal is open.</summary>
    internal bool WantsTerminal
    {
        get;
        set
        {
            field = value;
            (value ? (Action)Attach : Detach)();
        }
    } = true;

    /// <summary>Gets a value indicating whether nobody can say that the Mate runs: a read failed, or a start couldn't be judged.</summary>
    public bool IsUnsure => !IsRunning && (_unread || _cantTell);

    private bool IsStopped => _status is not null && Is(_status, "stopped");

    /// <summary>Gets the button's words.</summary>
    public string ActionLabel
    {
        get
        {
            var words = _status is null || IsStopped ? "Start the Mate" : "Restart";
            return _unread || _cantTell ? "Try again" : words;
        }
    }

    /// <summary>Gets a value indicating whether the button shows: the Mate's state was read or failed to read, and no start or question is up.</summary>
    public bool ShowsAction => (_status is not null || _unread) && !IsStarting && !IsAsking;

    /// <summary>Gets a value indicating whether "are you sure" shows.</summary>
    public bool IsAsking
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowsAction));
        }
    }

    /// <summary>Gets a value indicating whether a start is on its way.</summary>
    public bool IsStarting
    {
        get;
        private set
        {
            Set(ref field, value);
            OnChanged(nameof(ShowsAction));
        }
    }

    /// <inheritdoc />
    public PhoneCommand Reload { get; }

    /// <summary>Gets the Start or Restart tap.</summary>
    public PhoneCommand Act { get; }

    /// <summary>Gets the yes to "are you sure".</summary>
    public PhoneCommand Confirm { get; }

    /// <summary>Gets the no to "are you sure".</summary>
    public PhoneCommand Keep { get; }

    /// <summary>
    /// Whether the tab is on screen with the link up and the app in front. Off ends the stream and withdraws an open question.
    /// </summary>
    /// <param name="on">True while it is.</param>
    public void Shown(bool on)
    {
        _shown = on;
        if (on)
        {
            Attach();
            return;
        }

        IsAsking = false;
        Detach();
    }

    /// <summary>Reads where the Mate stands. A failed read keeps the terminal and offers only "Try again".</summary>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>When the answer is in.</returns>
    internal async Task Refresh(CancellationToken cancellationToken)
    {
        if (IsStarting)
        {
            return;
        }

        var asked = _answers;
        var answer = await _read(cancellationToken).ConfigureAwait(true);
        // why: a read that started before a restart would put the old session's state back
        if (asked != _answers || IsStarting)
        {
            return;
        }

        if (answer.IsError)
        {
            // why: a Start drawn from a state that couldn't be read would be a guess
            (_unread, IsAsking) = (true, false);
            Message = "Couldn't read the Mate: " + answer.Error.Message;
            Relabel();
            return;
        }

        Take(answer.Value);
    }

    public void Dispose() => Shown(on: false);

    private static bool Is(MateStatusView status, string state) => string.Equals(status.State, state, StringComparison.Ordinal);

    private Task Ask()
    {
        if (_unread)
        {
            return Refresh(CancellationToken.None);
        }

        IsAsking = _shown && _status is not null;
        return Task.CompletedTask;
    }

    private async Task Restart()
    {
        IsAsking = false;
        IsStarting = true;
        Detach();
        (_failed, _cantTell) = (null, false);
        Message = MateWords.Starting;
        try
        {
            // why: what the screen shows may be old; only the Restart question may stop a Mate
            var answer = await (IsStopped ? _start : _restart)(CancellationToken.None).ConfigureAwait(true);
            _answers++;
            if (answer.IsError)
            {
                _cantTell = string.Equals(answer.Error.Code, CantTell, StringComparison.Ordinal);
                _failed = Message = MateWords.NotStarted(answer.Error, _cantTell);
            }
            else
            {
                Take(answer.Value);
            }
        }
        finally
        {
            IsStarting = false;
        }

        if (_failed is null)
        {
            Attach();
            return;
        }

        // why: what the computer runs now is read, never guessed; the restart itself is not sent again
        await Refresh(CancellationToken.None).ConfigureAwait(true);
    }

    private void Relabel()
    {
        foreach (var name in (string[])[nameof(ActionLabel), nameof(Question), nameof(Consequence), nameof(YesLabel), nameof(NoLabel), nameof(IsRunning), nameof(IsKnownStopped), nameof(IsUnsure), nameof(ShowsAction)])
        {
            OnChanged(name);
        }
    }

    private void Take(MateStatusView status)
    {
        var replaced = _status is null || !Is(_status, status.State);
        (_status, _unread) = (status, false);
        // why: the computer stops the old Mate before it starts the new one, so "stopped" after a failed try must not hide why it failed
        if ((replaced && Is(status, "running")) || (_cantTell && !Is(status, "stopped")))
        {
            (_failed, _cantTell) = (null, false); // said until the Mate comes to run, "cannot tell" until it can, or the next try
        }

        Message = _failed ?? status.State switch
        {
            "running" => string.Empty,
            "stale" => MateWords.Stale,
            _ => MateWords.Stopped,
        };
        if (replaced)
        {
            IsAsking = false; // the question was about the state that just went
            Detach();
            Pane = Is(status, "running") ? Pane : null;
        }

        Relabel();
        Attach();
    }

    private void Attach()
    {
        if (!_shown || !WantsTerminal || IsStarting || _terminal is not null || _status is not { } status || !Is(status, "running"))
        {
            return;
        }

        _terminal = _open(new WallTarget(RouteProvider, status.Session));
        Pane = _terminal.View;
    }

    private void Detach()
    {
        _terminal?.Dispose();
        _terminal = null;
    }
}
