using Aw.Kernel;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Platform;

namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The restart from the Unreadable banner (<see cref="SindriStartViewModel"/>, continued).</summary>
internal sealed partial class SindriStartViewModel
{
    private static readonly TimeSpan StopPoll = TimeSpan.FromMilliseconds(200);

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
}
