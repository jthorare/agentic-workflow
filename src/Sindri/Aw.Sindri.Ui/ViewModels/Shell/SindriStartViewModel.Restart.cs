using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;
using Aw.Sindri.Ui.ViewModels.Components;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The restart from the Unreadable banner (<see cref="SindriStartViewModel"/>, continued).</summary>
internal sealed partial class SindriStartViewModel
{
    private static readonly TimeSpan StopPoll = TimeSpan.FromMilliseconds(200);
    private int? _stuckPid;

    /// <summary>The command that ends an old Sindri that does not end by itself, or empty. The app ends no process.</summary>
    public string StuckCommand { get; private set => Set(ref field, value); } = string.Empty;

    /// <summary>True when <see cref="StuckCommand"/> shows.</summary>
    public bool IsStuck => StuckCommand.Length > 0;

    /// <summary>The command's Copy button, or null when there is no clipboard or nothing is stuck.</summary>
    public CopyAction? StuckCopy { get; private set => Set(ref field, value); }

    /// <summary>Copies <see cref="StuckCommand"/>.</summary>
    /// <returns>A task that completes once the clipboard answered.</returns>
    public Task CopyStuck() => StuckCopy?.Run(StuckCommand, CancellationToken.None) ?? Task.CompletedTask;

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
        if (await Gone(running, pid).ConfigureAwait(true))
        {
            running.Release();
            Start();
            return;
        }

        _stuckPid = pid;
        ShowStuck(pid);
    }

    // Retry while the old process still runs says so again; once it has ended the stuck state goes and the start goes on.
    private bool StillStuck()
    {
        if (_stuckPid is not { } pid)
        {
            return false;
        }

        if (starter is not null && starter.IsRunning(pid))
        {
            ShowStuck(pid);
            return true;
        }

        ClearStuck();
        return false;
    }

    private void ShowStuck(int pid)
    {
        RestartProblem = Labels.StillStopping(pid);
        StuckCommand = Labels.EndProcess(pid);
        StuckCopy ??= clipboard is null ? null : new CopyAction(clipboard, clock, Labels.Copy + " " + StuckCommand);
        OnChanged(nameof(IsStuck));
        Show(StartStage.DidntStart, RestartProblem, string.Empty, Labels.Retry);
    }

    private void ClearStuck()
    {
        _stuckPid = null;
        StuckCommand = string.Empty;
        StuckCopy = null;
        OnChanged(nameof(IsStuck));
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
}
