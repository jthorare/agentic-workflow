namespace Aw.RemoteLink.Core;

/// <summary>The dial that runs beside the old link, with its own way to be given up. It ends as its outcome is taken or as it is closed.</summary>
internal sealed class RaceDial : IDisposable
{
    private readonly CancellationTokenSource _stop;
    private DialOutcome? _ended;

    internal RaceDial(Func<CancellationToken, Task<DialOutcome>> dial, CancellationToken stop)
    {
        _stop = CancellationTokenSource.CreateLinkedTokenSource(stop);
        Outcome = Keep(dial(_stop.Token));
    }

    /// <summary>Gets the dial.</summary>
    internal Task<DialOutcome> Outcome { get; }

    /// <summary>Gets the new link, when the dial has one by now.</summary>
    internal LiveLink? Live => Volatile.Read(ref _ended)?.Live;

    /// <summary>Gets a value indicating whether the dial is over with a failure that the next try may get past: it opened nothing.</summary>
    internal bool FailedForNow => Volatile.Read(ref _ended) is { Live: null } failed && LinkRules.Retries(failed.Failure ?? LinkFailure.Other, attempt: 1);

    /// <summary>Gives the dial up, waits until it has ended and releases what it opened, also when its answer came after all.</summary>
    /// <returns>A task that ends when nothing of the dial is left.</returns>
    internal async Task Close()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        await ((Task)Outcome).ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        Live?.Release();
        Dispose();
    }

    /// <inheritdoc />
    public void Dispose() => _stop.Dispose();

    // The outcome is kept before the task reads as ended.
    private async Task<DialOutcome> Keep(Task<DialOutcome> dial)
    {
        var outcome = await dial.ConfigureAwait(false);
        Volatile.Write(ref _ended, outcome);
        return outcome;
    }
}
