using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Components;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The restart from the Unreadable banner (<see cref="SindriStartViewModel"/>, continued).</summary>
internal sealed partial class SindriStartViewModel
{
    private static readonly TimeSpan _stopPoll = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan _stuckPoll = TimeSpan.FromSeconds(1);
    private (int Pid, DateTimeOffset? StartedAt)? _stuck;

    /// <summary>The command that ends an old Sindri that does not end by itself, or empty. The app ends no process.</summary>
    public string StuckCommand { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when <see cref="StuckCommand"/> shows.</summary>
    public bool IsStuck => StuckCommand.Length > 0;

    /// <summary>The command's Copy button, or null when there is no clipboard or nothing is stuck.</summary>
    public CopyAction? StuckCopy { get; private set => Set(ref field, value); }

    /// <summary>Copies <see cref="StuckCommand"/>.</summary>
    /// <returns>A task that completes once the clipboard answered.</returns>
    public Task CopyStuck() => CheckStuck() && StuckCopy is { } copy ? copy.Run(StuckCommand, CancellationToken.None) : Task.CompletedTask;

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
        _attempt++;   // an earlier start's 30 s wait and the old serve's exit say nothing about this restart
        _launch = 0;
        ClearStuck();
        Show(StartStage.Starting, Labels.RestartingSindri, string.Empty, string.Empty);
        var old = (Pid: pid, StartedAt: running.StartedAt(pid));
        if (await Gone(running, old.Pid, old.StartedAt).ConfigureAwait(true))
        {
            running.Release();
            Start();
            return;
        }

        _stuck = old;
        ShowStuck();
        _ = WatchStuck(old);
    }

    // Retry while the old process still runs says so again; once it has ended the stuck state goes and the start goes on.
    private bool StillStuck()
    {
        if (!CheckStuck())
        {
            return false;
        }

        ShowStuck();
        return true;
    }

    // True while the old process still runs. Once it has ended, the command that names its id goes: the id is free for another process.
    private bool CheckStuck()
    {
        if (_stuck is not { } old)
        {
            return false;
        }

        if (starter is not null && starter.IsRunning(old.Pid, old.StartedAt))
        {
            return true;
        }

        ClearStuck();
        starter?.Release();
        if (Stage == StartStage.DidntStart)
        {
            RestartProblem = Labels.OldEnded;
            Show(StartStage.DidntStart, Labels.OldEnded, string.Empty, Labels.Retry);
        }

        return false;
    }

    private async Task WatchStuck((int Pid, DateTimeOffset? StartedAt) old)
    {
        while (_stuck == old && CheckStuck())
        {
            await Task.Delay(_stuckPoll, clock).ConfigureAwait(true);
        }
    }

    // Without a start time the id can't be checked against reuse, so no command is offered.
    private void ShowStuck()
    {
        if (_stuck is not { } old)
        {
            return;
        }

        RestartProblem = Labels.StillStopping(old.Pid);
        StuckCommand = old.StartedAt is null ? string.Empty : Labels.EndProcess(old.Pid);
        StuckCopy ??= clipboard is null || StuckCommand.Length == 0 ? null : new CopyAction(clipboard, clock, Labels.Copy + " " + StuckCommand);
        OnChanged(nameof(IsStuck));
        Show(StartStage.DidntStart, RestartProblem, string.Empty, Labels.Retry);
    }

    private void ClearStuck()
    {
        _stuck = null;
        StuckCommand = string.Empty;
        StuckCopy = null;
        OnChanged(nameof(IsStuck));
    }

    // The old serve holds its lease until its process ends: a start before that is refused. True once it ended, false after Wait.
    private async Task<bool> Gone(ISindriStarter running, int pid, DateTimeOffset? startedAt)
    {
        var until = clock.GetUtcNow() + Wait;
        while (running.IsRunning(pid, startedAt))
        {
            if (clock.GetUtcNow() >= until)
            {
                return false;
            }

            await Task.Delay(_stopPoll, clock).ConfigureAwait(true);
        }

        return true;
    }
}
