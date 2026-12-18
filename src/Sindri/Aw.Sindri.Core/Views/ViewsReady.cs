using Aw.Kernel;
using Aw.Sindri.Core.Ledger;

namespace Aw.Sindri.Core.Views;

/// <summary>The wait of a command that decides from the views (API spec §2.1): until they reach the ledger head, at most <see cref="Limit"/>. A rebuild or a stall answers at once.</summary>
public static class ViewsReady
{
    /// <summary>How long a command waits for the views.</summary>
    public static readonly TimeSpan Limit = TimeSpan.FromSeconds(2);

    /// <summary>Waits for the views.</summary>
    /// <param name="views">The projector's progress.</param>
    /// <param name="ledger">The ledger, for its head.</param>
    /// <param name="notDone">What didn't happen, for the refusal: "the command wasn't run".</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>Success, SND-API-010 while they rebuild, SND-VIEW-001 while they stall, or SND-API-011 when they are still behind.</returns>
    public static ValueTask<Result<Unit>> Wait(IProjectorStatus views, ILedgerStore ledger, string notDone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(ledger);
        return WaitForHead(views, ledger.Head, notDone, cancellationToken);
    }

    /// <summary>Waits for the views to catch up to <paramref name="ledger"/>.</summary>
    /// <param name="views">The projector's progress.</param>
    /// <param name="ledger">The ledger reader, for its head.</param>
    /// <param name="notDone">What didn't happen, for the refusal: "the command wasn't run".</param>
    /// <param name="cancellationToken">Cancels the wait.</param>
    /// <returns>Success, SND-API-010 while they rebuild, SND-VIEW-001 while they stall, or SND-API-011 when they are still behind.</returns>
    public static ValueTask<Result<Unit>> Wait(IProjectorStatus views, ILedgerReader ledger, string notDone, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(views);
        ArgumentNullException.ThrowIfNull(ledger);
        return WaitForHead(views, ledger.Head, notDone, cancellationToken);
    }

    private static async ValueTask<Result<Unit>> WaitForHead(
        IProjectorStatus views,
        Func<CancellationToken, ValueTask<Result<long>>> readHead,
        string notDone,
        CancellationToken cancellationToken)
    {
        if (Blocked(views.Current, notDone) is { } blocked)
        {
            return blocked;
        }

        var head = await readHead(cancellationToken).ConfigureAwait(false);
        if (head.IsError)
        {
            return head.Error;
        }

        var waited = await views.WaitFor(head.Value, Limit, cancellationToken).ConfigureAwait(false);
        return Blocked(views.Current, notDone) is { } after ? after : waited;   // a stall or rebuild that began before or during the wait is named, never SND-API-011 or empty-view read
    }

    private static Error? Blocked(ViewsStatus status, string notDone)
    {
        if (status.Stalled)
        {
            return SindriErrors.ViewsStalled.With($"views {status.StalledPhrase()}; {notDone} (fix: {status.StalledFix()})");
        }

        return status.Rebuilding ? SindriErrors.ViewsRebuilding.With($"views are rebuilding; {notDone}, retry in a moment") : null;
    }
}
