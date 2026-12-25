using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>
/// The Not running page's start states (first-run spec §4.1, decision 2a). The shell calls <see cref="Begin"/> once when the
/// app first finds Sindri down; Start Sindri and Retry call <see cref="Start"/>. The follower's 2 s looks decide when Sindri
/// answered (<see cref="Reset"/>); this class only waits <see cref="Wait"/> for it and then says why it didn't.
/// </summary>
/// <param name="starter">Starts the program; null when the head has none.</param>
/// <param name="clock">The clock for the wait.</param>
/// <param name="log">The app's log; none when null.</param>
internal sealed class SindriStartViewModel(ISindriStarter? starter, TimeProvider clock, ILogger? log = null) : ObservableObject
{
    /// <summary>How long the app waits for Sindri to answer after a start.</summary>
    internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan StopPoll = TimeSpan.FromMilliseconds(200);
    private const string AlreadyRunningCode = "SND-LEASE-001";
    private readonly ILogger _log = log ?? NullLogger.Instance;
    private SynchronizationContext? _ui;
    private bool _watching;
    private int _attempt;
    private int _launch;
    private bool _begun;
    private string _page = "Home";

    /// <summary>Which state shows.</summary>
    public StartStage Stage { get; private set => Set(ref field, value); }

    /// <summary>True when there is a starter to use.</summary>
    public bool CanStart { get; } = starter is not null;

    /// <summary>The line under the title, or empty when the page's own reason shows.</summary>
    public string Message { get; private set => Set(ref field, value); } = starter is null ? string.Empty : Labels.StartSentence;

    /// <summary>The window moved to another page: the plain page's sentence names it (#3719).</summary>
    /// <param name="pageName">The page's name.</param>
    public void ShowPage(string pageName)
    {
        _page = pageName;
        if (Stage == StartStage.Idle && CanStart)
        {
            Message = Sentence();
        }
    }

    /// <summary>True when <see cref="Message"/> has words.</summary>
    public bool HasMessage => Message.Length > 0;

    /// <summary>True whenever a start state shows (Starting, Didn't start, Already starting, not installed): the page's own Not running reason (no endpoint record), its path and the Looks again line would answer the same question a second time. Only the plain page keeps them.</summary>
    public bool HidesNotRunningReason => Stage != StartStage.Idle;

    /// <summary>True when <see cref="Details"/> has words.</summary>
    public bool HasDetails => Details.Length > 0;

    /// <summary>True in the plain page (nothing started), where the page's own reason and, with no starter, the terminal command show.</summary>
    public bool IsIdle => Stage == StartStage.Idle;

    /// <summary>True when the card shows the terminal command: nothing started and no starter to do it.</summary>
    public bool ShowsTerminalCommand => IsIdle && !CanStart;

    /// <summary>The disclosure text, or empty.</summary>
    public string Details { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>The primary button's label, or empty when the state has none.</summary>
    public string Primary { get; private set => Set(ref field, value); } = starter is null ? string.Empty : Labels.StartSindri;

    /// <summary>True when the primary button shows.</summary>
    public bool HasPrimary => Primary.Length > 0;

    /// <summary>The shell's state changed (first-run decision 2a, #3643): the first resolved state decides whether the app starts Sindri on its own; a connecting state changes nothing; only a connected one releases the start.</summary>
    /// <param name="state">The shell's new state.</param>
    public void Observe(ShellState state)
    {
        switch (state)
        {
            case ShellState.Connecting:
                break;   // nothing is known yet: not the app's first answer, and not a boot's end
            case ShellState.NotRunning:
                Begin();   // starts only when this is the first answer the app got
                break;
            case ShellState.Normal:
                _begun = true;
                Reset();
                break;
            case ShellState.VersionMismatch:
            case ShellState.Stale:
            case ShellState.Unreadable:
            default:
                _begun = true;   // Sindri answered once (stale, unreadable, another version): a later outage is not the app's to start
                break;
        }
    }

    /// <summary>Starts Sindri once, when the app first finds it down. Later outages show the page with its button.</summary>
    public void Begin()
    {
        if (_begun || starter is null)
        {
            return;
        }

        _begun = true;
        Start();
    }

    /// <summary>Starts Sindri now (Start Sindri, Retry).</summary>
    public void Start()
    {
        if (starter is null)
        {
            return;
        }

        _begun = true;
        if (!_watching)
        {
            // The program's exit arrives on a pool thread: take the UI context now, on the UI thread, to answer on it.
            _ui = SynchronizationContext.Current;
            starter.Exited += OnProgramExited;
            _watching = true;
        }

        var attempt = ++_attempt;
        SindriStartLog.Began(_log, attempt);
        var result = starter.Start();
        _launch = starter.Launch;
        if (result.IsError)
        {
            starter.Release();
            Show(StartStage.DidntStart, Labels.DidntStart(result.Error.Message), Labels.StartDetails(starter.LogPath), Labels.Retry);
            return;
        }

        if (result.Value == SindriStartOutcome.NotInstalled)
        {
            Show(StartStage.NotInstalled, Labels.NotInstalled, Labels.InstallDetails, string.Empty);
            return;
        }

        Show(StartStage.Starting, Labels.StartingSindri, string.Empty, string.Empty);
        _ = Expire(attempt);
    }

    /// <summary>True while a restart is in flight.</summary>
    public bool IsRestarting { get; private set => Set(ref field, value); }

    /// <summary>Why the last restart didn't happen, or empty.</summary>
    public string RestartProblem { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>Restarts a Sindri that answers but can't be read.</summary>
    /// <param name="stop">Asks the running one to stop for a restart.</param>
    /// <returns>A task that ends when the new one was started, or the restart failed.</returns>
    public async Task Restart(Func<Task<Result<StopAcceptedView>>> stop)
    {
        if (starter is null || IsRestarting)
        {
            return;
        }

        (IsRestarting, RestartProblem) = (true, string.Empty);
        try
        {
            var stopped = await stop().ConfigureAwait(true);
            if (stopped.IsError)
            {
                RestartProblem = Labels.RestartRefused(stopped.Error);
                return;
            }

            await StartAfter(starter, stopped.Value.Pid).ConfigureAwait(true);
        }
        finally
        {
            IsRestarting = false;
        }
    }

    // The old serve stops answering before its process ends, so the Not running card shows meanwhile: it says so and has no button.
    private async Task StartAfter(ISindriStarter running, int pid)
    {
        Show(StartStage.Starting, Labels.RestartingSindri, string.Empty, string.Empty);
        if (await Gone(running, pid).ConfigureAwait(true))
        {
            running.Release();
            Start();
            return;
        }

        RestartProblem = Labels.StillStopping(pid);
        Show(StartStage.DidntStart, RestartProblem, string.Empty, Labels.Retry);
    }

    // The old serve holds its lease until its process ends: a start before that is refused. True once it ended, false after Wait.
    private async Task<bool> Gone(ISindriStarter running, int pid)
    {
        var until = clock.GetUtcNow() + Wait;
        while (running.IsRunning(pid))
        {
            if (clock.GetUtcNow() >= until)
            {
                return false;
            }

            await Task.Delay(StopPoll, clock).ConfigureAwait(true);
        }

        return true;
    }

    // Home keeps its own sentence (what Home loads); any other page is named.
    private string Sentence() => string.Equals(_page, "Home", StringComparison.Ordinal) ? Labels.StartSentence : Labels.StartSentenceFor(_page);

    /// <summary>Sindri answered or the page left: back to the plain page.</summary>
    public void Reset()
    {
        if (IsRestarting)
        {
            return;   // the serve that was told to stop may still answer
        }

        RestartProblem = string.Empty;
        _attempt++;
        starter?.Release();
        if (Stage != StartStage.Idle)
        {
            Show(StartStage.Idle, CanStart ? Sentence() : string.Empty, string.Empty, CanStart ? Labels.StartSindri : string.Empty);
        }
    }

    // The started program ended while the page waits: say why now, not after the 30 s.
    private void OnProgramExited(object? sender, SindriExitedEventArgs e)
    {
        if (_ui is { } ui)
        {
            ui.Post(static state => { var (model, args) = ((SindriStartViewModel, SindriExitedEventArgs))state!; model.ProgramExited(args); }, (this, e));   // why: Post's state is the object it was handed
        }
        else
        {
            ProgramExited(e);
        }
    }

    // The current start's program ended while the page waits: say why now, with its exit code. An older launch's exit changes nothing.
    private void ProgramExited(SindriExitedEventArgs e)
    {
        SindriStartLog.ProgramExited(_log, e.Launch, e.ExitCode, _attempt, Stage);
        if (Stage == StartStage.Starting && e.Launch == _launch)
        {
            Ended(_attempt, e.ExitCode);
        }
    }

    // Waits Wait; if no Reset or newer start came, says why nothing answered.
    private async Task Expire(int attempt)
    {
        try
        {
            await Task.Delay(Wait, clock).ConfigureAwait(true);
        }
        catch (OperationCanceledException)
        {
            return;
        }

        SindriStartLog.WaitEnded(_log, attempt, _attempt, Stage);
        Ended(attempt);
    }

    // The wait is over for this attempt (the 30 s ran out or the program ended): nothing answered, so say why. A later call for a start that already ended does nothing.
    private void Ended(int attempt, int? exitCode = null)
    {
        if (attempt != _attempt || starter is null || Stage != StartStage.Starting)
        {
            return;
        }

        starter.Release();
        var error = starter.LastError();
        if (error is not null && error.Contains(AlreadyRunningCode, StringComparison.Ordinal))
        {
            Show(StartStage.AlreadyStarting, Labels.AlreadyStarting, string.Empty, string.Empty);
            return;
        }

        var said = StartError.Reason(error);
        Show(StartStage.DidntStart, exitCode is { } code ? Labels.DidntStartExit(said, code) : Labels.DidntStart(said), Labels.StartDetails(starter.LogPath), Labels.Retry);
    }

    private void Show(StartStage stage, string message, string details, string primary)
    {
        Stage = stage;
        Message = message;
        Details = details;
        Primary = primary;
        OnChanged(nameof(HasPrimary));
        OnChanged(nameof(HidesNotRunningReason));
        OnChanged(nameof(HasMessage));
        OnChanged(nameof(HasDetails));
        OnChanged(nameof(IsIdle));
        OnChanged(nameof(ShowsTerminalCommand));
    }
}
