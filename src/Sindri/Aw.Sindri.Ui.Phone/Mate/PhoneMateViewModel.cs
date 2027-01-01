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
internal sealed partial class PhoneMateViewModel : ObservableObject, IPhoneTab, IDisposable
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
    private int _reads;
    private int _latestShown;
    private string? _failed;
    private bool _cantTell;
    private bool _unread;

    /// <summary>The tab over its ports.</summary>
    /// <param name="read">Reads where the Mate stands.</param>
    /// <param name="restart">Starts the Mate, or replaces it. Sent once.</param>
    /// <param name="start">Starts the Mate, and leaves one that is there alone. Sent once.</param>
    /// <param name="open">Opens a terminal of one session.</param>
    /// <param name="clock">The clock.</param>
    internal PhoneMateViewModel(
        Func<CancellationToken, Task<Result<MateStatusView>>> read,
        Func<CancellationToken, Task<Result<MateStatusView>>> restart,
        Func<CancellationToken, Task<Result<MateStatusView>>> start,
        Func<WallTarget, IWallTerminal> open,
        TimeProvider clock)
    {
        (_read, _restart, _start, _open, Clock) = (read, restart, start, open, clock);
        Reload = new PhoneCommand(() => Refresh(CancellationToken.None));
        Act = new PhoneCommand(Ask);
        Confirm = new PhoneCommand(Approve);
        Keep = new PhoneCommand(() => IsAsking = false);
    }

    /// <summary>The tab of one computer.</summary>
    /// <param name="context">What it is made from.</param>
    /// <returns>The view model.</returns>
    internal static PhoneMateViewModel For(PhoneTabContext context) => new(
        cancellationToken => context.Api.GetMate(context.Address(), cancellationToken),
        cancellationToken => context.Api.RestartMate(context.Address(), cancellationToken),
        cancellationToken => context.Api.StartMate(context.Address(), cancellationToken),
        PhoneTerminal.For(context),
        context.Clock)
    {
        RestartFresh = cancellationToken => context.Api.RestartMate(context.Address(), fresh: true, cancellationToken),
        SwitchAgent = (body, cancellationToken) => context.Api.SwitchMate(context.Address(), body, cancellationToken),
        Gate = context.BiometricGate,
        Mismatch = MatePorts.MismatchOf(context),
    };

    /// <summary>Gets the terminal's screen, or null before there was one.</summary>
    public Control? Pane { get; private set => Set(ref field, value); }

    /// <summary>Gets the terminal's two buttons, or null before there was one.</summary>
    public object? Tools { get; private set => Set(ref field, value); }

    /// <summary>Gets the line that says why there is no live terminal; empty otherwise.</summary>
    public string Message { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Gets the question "are you sure" asks.</summary>
    public string Question => (_fresh, IsStopped) switch
    {
        (true, _) => "Start a new conversation?",
        (_, true) => "Start the Mate?",
        _ => "Restart the Mate?",
    };

    /// <summary>Gets what a yes does, in words.</summary>
    public string Consequence => (_fresh, IsStopped) switch
    {
        (true, _) => "The Mate restarts and remembers nothing of this conversation. What it is doing stops. " + (Gate?.Guidance ?? $"{Gate?.Label}."),
        (_, true) => "A new agent session starts on your computer with your full rights.",
        _ => "Its session on your computer is replaced, and what it is doing stops.",
    };

    /// <summary>Gets the yes button's words.</summary>
    public string YesLabel => (_fresh, IsStopped) switch
    {
        (true, _) => "Start fresh",
        (_, true) => "Start",
        _ => "Restart",
    };

    /// <summary>Gets a value indicating whether a yes stops something: a restart does, a start doesn't.</summary>
    public bool YesStops => _fresh || !IsStopped;

    /// <summary>Gets the no button's words.</summary>
    public string NoLabel => IsStopped && !_fresh ? "Not now" : "Keep it";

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
            if (IsChecking)
            {
                return MateWords.Checking;
            }

            var words = _status is null || IsStopped ? "Start the Mate" : "Restart";
            if (IsStillOpen)
            {
                return "Check again"; // it only reads: nothing is sent while the first start is open
            }

            return _unread || _cantTell || IsSlow ? "Try again" : words;
        }
    }

    /// <summary>Gets a value indicating whether the button shows: the Mate's state was read or failed to read, and no question or fresh start is up.</summary>
    // A Mate that the open start made gets no button while a read finds it running: a restart would replace it.
    public bool ShowsAction => IsChecking
        || ((_status is not null || _unread) && (!IsStarting || IsSlow) && !IsAsking && !(IsStillOpen && _failed is null && IsRunning && !_unread));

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
            OnChanged(nameof(IsWaiting));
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
        EndLook();
        Detach();
    }

    public void Dispose()
    {
        EndWait();
        _waiting?.Dispose();
        Shown(on: false);
        _looking?.Dispose();
    }

    private static bool Is(MateStatusView status, string state) => string.Equals(status.State, state, StringComparison.Ordinal);

    private Task Ask()
    {
        if (IsSlow)
        {
            return GiveUp();
        }

        // why: while the first start is open a second one could replace the Mate it makes, so this only reads
        if (_unread || IsStillOpen)
        {
            return Check();
        }

        PutQuestion(fresh: false);
        return Task.CompletedTask;
    }

    private void Relabel()
    {
        foreach (var name in (string[])[nameof(ActionLabel), nameof(Question), nameof(Consequence), nameof(YesLabel), nameof(YesStops), nameof(NoLabel), nameof(IsRunning), nameof(IsKnownStopped), nameof(IsUnsure), nameof(ShowsAction), nameof(Provider), nameof(Model), nameof(Note), nameof(CanChange)])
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

        Say(status);
        if (replaced)
        {
            IsAsking = false; // the question was about the state that just went
            Detach();
            (Pane, Tools) = Is(status, "running") ? (Pane, Tools) : (null, null);
        }

        Relabel();
        Attach();
    }

    private void Say(MateStatusView status)
    {
        // why: the open start may still be on its way, so "isn't running" would claim more than is known
        if (IsStillOpen && !Is(status, "running"))
        {
            _failed ??= _stillOpen;
        }

        Message = _failed ?? status.State switch
        {
            "running" => string.Empty,
            "stale" => MateWords.Stale,
            _ => MateWords.Stopped,
        };
    }

    private void Attach()
    {
        if (!_shown || !WantsTerminal || IsStarting || _terminal is not null || _status is not { } status || !Is(status, "running"))
        {
            return;
        }

        _terminal = _open(new WallTarget(RouteProvider, status.Session));
        (Tools, Pane) = (_terminal.TakeTools(), _terminal.View);
    }

    private void Detach()
    {
        _terminal?.Dispose();
        _terminal = null;
    }
}
