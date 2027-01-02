using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// A red pull request whose base branch fails the same checks wakes nobody (issue 6950): the card says so in one line, and the run asks again. Once the base
/// passes one of them the agent gets the line and the card says that. A base that can't be read wakes on a first look; a card that waits already goes on waiting
/// then. After the step's twelve hours the card says that nobody was told.
/// </summary>
/// <param name="bases">The base branches' checks.</param>
/// <param name="store">The ledger, for the card's line.</param>
/// <param name="runs">When the asking run started.</param>
/// <param name="clock">Says how long it has asked.</param>
[AwService(AwServiceLifetime.Scoped)]
internal sealed class BoardMainRed(BoardBaseChecks bases, BoardBindings store, IWorkflowRunStore runs, TimeProvider clock)
{
    /// <summary>
    /// Whether every failed check of the head also fails on the base branch, and the commit of the base that says so; null when the branch could not be read.
    /// The branch is read by its name: the base commit a pull request records does not move with the branch. Only the names are compared.
    /// </summary>
    internal async ValueTask<BaseRed> FailsToo(string link, PullView pull, CancellationToken cancellationToken)
    {
        var failed = Failed(pull.Checks);
        if (failed.Count == 0)
        {
            return new BaseRed(FailsToo: false, Commit: null);
        }

        if (pull.Base is not { Length: > 0 } branch)
        {
            return new BaseRed(FailsToo: null, Commit: null);
        }

        var read = await bases.Of(link, branch, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return new BaseRed(FailsToo: null, Commit: null);
        }

        var commit = BaseBranchChecks.FailsToo(read.Value, failed);
        return new BaseRed(commit is not null, commit);
    }

    /// <summary>Whether the card waits for the base branch with this head.</summary>
    internal async ValueTask<Result<bool>> Waits(string pr, string head, BoardCardId card, CancellationToken cancellationToken)
    {
        var held = await store.Ledger.ByKey(Key(BoardAutoMoveReasons.MainRed, pr, head, card), cancellationToken).ConfigureAwait(false);
        if (held.IsError || held.Value is null)
        {
            return held.IsError ? held.Error : false;
        }

        var over = await store.Ledger.ByKey(Key(BoardAutoMoveReasons.MainRedOver, pr, head, card), cancellationToken).ConfigureAwait(false);
        return over.IsError ? over.Error : over.Value is null;
    }

    /// <summary>
    /// Whether the card waits for the base branch now, and writes its line when that changed: it waits, its agent is told after all, or the run gave up. A head is
    /// written once each way.
    /// </summary>
    internal async ValueTask<Result<bool>> Say(BoardWakeAsk ask, BoardCardRow row, BaseRed there, CancellationToken cancellationToken)
    {
        var card = row.Id;
        var failsToo = there.FailsToo;
        var waited = failsToo == true ? Results.Success(value: true) : await Waits(ask.Pr, ask.HeadSha, card, cancellationToken).ConfigureAwait(false);
        if (waited.IsError || !waited.Value)
        {
            return await Clear(ask, row, waited, cancellationToken).ConfigureAwait(false);
        }

        var holds = failsToo ?? true;
        var reason = holds ? await Holding(ask, card, cancellationToken).ConfigureAwait(false) : BoardAutoMoveReasons.MainRedOver;
        if (reason.IsError)
        {
            return reason.Error;
        }

        var written = await Write(ask, row, reason.Value, Short(there.Commit), cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : holds;
    }

    // why: this commit never waited, so a line that says the card waits is about an older one
    private async ValueTask<Result<bool>> Clear(BoardWakeAsk ask, BoardCardRow row, Result<bool> waited, CancellationToken cancellationToken)
    {
        // why HeadSeen: a late run of an older commit must not drop a newer one's line while the forge can't be read
        if (waited.IsError || !ask.HeadSeen || row.AutoMove?.Reason is not (BoardAutoMoveReasons.MainRed or BoardAutoMoveReasons.MainRedGaveUp))
        {
            return waited;
        }

        var dropped = await Write(ask, row, BoardAutoMoveReasons.MainRedCleared, detail: null, cancellationToken).ConfigureAwait(false);
        return dropped.IsError ? dropped.Error : false;
    }

    private static string? Short(string? commit) => commit is { Length: > 7 } sha ? sha[..7] : commit;

    // why the number: the ledger records a key once, so a line that was taken away comes back under the next one. While the card shows it, or later news about
    // something else, nothing more is written
    private async ValueTask<Result<Unit>> Write(BoardWakeAsk ask, BoardCardRow row, string reason, string? detail, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var first = Key(reason, ask.Pr, ask.HeadSha, row.Id);
        var key = first;
        for (var number = 2; ; number++)
        {
            var entry = store.Events.Entry(EventTypes.BoardBindingSettled, new BoardBindingSettled(row.Id, Moved: false, reason) { Detail = detail }, key);
            var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
            if (appended.IsError)
            {
                return appended.Error;
            }

            if (!appended.Value.AlreadyRecorded || Stays(row.AutoMove, reason))
            {
                return Unit.Value;
            }

            key = string.Create(CultureInfo.InvariantCulture, $"{first}:{number}");
        }
    }

    private static bool Stays(BoardCardAutoMove? shown, string reason) =>
        shown is not null
        && (string.Equals(shown.Reason, reason, StringComparison.Ordinal)
            || shown.Reason is not (BoardAutoMoveReasons.MainRed or BoardAutoMoveReasons.MainRedOver or BoardAutoMoveReasons.MainRedGaveUp));

    // why: the workflow ends the wait after its limit without running the block again, so the last ask before it says so.
    // The limit counts from the commit's first wait too, so a rerun of its checks starts no new one
    private async ValueTask<Result<string>> Holding(BoardWakeAsk ask, BoardCardId card, CancellationToken cancellationToken)
    {
        var run = await runs.Get(ask.Run, cancellationToken).ConfigureAwait(false);
        var first = await store.Ledger.ByKey(Key(BoardAutoMoveReasons.MainRed, ask.Pr, ask.HeadSha, card), cancellationToken).ConfigureAwait(false);
        if (run.IsError || first.IsError)
        {
            return run.IsError ? run.Error : first.Error;
        }

        var started = run.Value.StartedAt;
        var since = first.Value?.Envelope.OccurredAt is { } waited && waited < started ? waited : started;
        var last = TimeSpan.FromSeconds(BoardCardWakeBlock.AskForSeconds - (BoardCardWakeBlock.AskEverySeconds / 2));
        return clock.GetUtcNow() - since >= last ? BoardAutoMoveReasons.MainRedGaveUp : BoardAutoMoveReasons.MainRed;
    }

    private static string Key(string reason, string pr, string head, BoardCardId card) => $"board.wake.{reason}:{pr}:{head}:{card.Value}";

    private static HashSet<string> Failed(PullChecks checks) =>
        (checks.Runs is { } runs ? runs.Where(static r => CheckConclusions.IsFailed(r.Conclusion)).Select(static r => r.Name) : checks.Failing).ToHashSet(StringComparer.Ordinal);
}
