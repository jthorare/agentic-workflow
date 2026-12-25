namespace Aw.Sindri.Ui.ViewModels.Shell;

/// <summary>The waits after a start (<see cref="SindriStartViewModel"/>, continued): 30 s for an answer, and the details line counting it.</summary>
internal sealed partial class SindriStartViewModel
{
    // The program runs: show Starting, count the seconds and give it Wait.
    private void Await(int attempt)
    {
        _since = clock.GetTimestamp();
        Show(StartStage.Starting, IsRestarting ? Labels.RestartingSindri : Labels.StartingSindri, Labels.WaitingFor(0), string.Empty);
        _ = Count(attempt);
        _ = Expire(attempt);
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

    // Moves the details line every second (#3663), until the state or the start it counts changes.
    private async Task Count(int attempt)
    {
        while (true)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), clock).ConfigureAwait(true);
            if (attempt != _attempt || Stage != StartStage.Starting)
            {
                return;
            }

            Seconds = (int)clock.GetElapsedTime(_since).TotalSeconds;
            Details = Labels.WaitingFor(Seconds.Value);
            OnChanged(nameof(Seconds));
        }
    }

    // Another start holds the lease: it gets the same wait, then the page says so and offers Retry.
    private async Task ExpireOther(int attempt)
    {
        await Task.Delay(Wait, clock).ConfigureAwait(true);
        if (attempt == _attempt && starter is not null && Stage == StartStage.AlreadyStarting)
        {
            Show(StartStage.DidntStart, Labels.OtherStartDidntAnswer, Labels.StartDetails(starter.LogPath), Labels.Retry);
        }
    }
}
