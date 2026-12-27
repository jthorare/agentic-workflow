using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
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
        var reason = holds ? await Holding(ask.Run, cancellationToken).ConfigureAwait(false) : BoardAutoMoveReasons.MainRedOver;
        if (reason.IsError)
        {
            return reason.Error;
        }

        var written = await Write(ask, card, reason.Value, Short(there.Commit), cancellationToken).ConfigureAwait(false);
        return written.IsError ? written.Error : holds;
    }

    // why: this commit never waited, so a line that says the card waits is about an older one
    private async ValueTask<Result<bool>> Clear(BoardWakeAsk ask, BoardCardRow row, Result<bool> waited, CancellationToken cancellationToken)
    {
        if (waited.IsError || row.AutoMove?.Reason is not (BoardAutoMoveReasons.MainRed or BoardAutoMoveReasons.MainRedGaveUp))
        {
            return waited;
        }

        var dropped = await Write(ask, row.Id, BoardAutoMoveReasons.MainRedCleared, detail: null, cancellationToken).ConfigureAwait(false);
        return dropped.IsError ? dropped.Error : false;
    }

    private static string? Short(string? commit) => commit is { Length: > 7 } sha ? sha[..7] : commit;

    private async ValueTask<Result<Unit>> Write(BoardWakeAsk ask, BoardCardId card, string reason, string? detail, CancellationToken cancellationToken)
    {
        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var entry = store.Events.Entry(EventTypes.BoardBindingSettled, new BoardBindingSettled(card, Moved: false, reason) { Detail = detail }, Key(reason, ask.Pr, ask.HeadSha, card));
        var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    // why: the workflow ends the wait after its limit without running the block again, so the last ask before it says so
    private async ValueTask<Result<string>> Holding(WorkflowRunId id, CancellationToken cancellationToken)
    {
        var run = await runs.Get(id, cancellationToken).ConfigureAwait(false);
        if (run.IsError)
        {
            return run.Error;
        }

        var last = TimeSpan.FromSeconds(BoardCardWakeBlock.AskForSeconds - (BoardCardWakeBlock.AskEverySeconds / 2));
        return clock.GetUtcNow() - run.Value.StartedAt >= last ? BoardAutoMoveReasons.MainRedGaveUp : BoardAutoMoveReasons.MainRed;
    }

    private static string Key(string reason, string pr, string head, BoardCardId card) => $"board.wake.{reason}:{pr}:{head}:{card.Value}";

    private static HashSet<string> Failed(PullChecks checks) =>
        (checks.Runs is { } runs ? runs.Where(static r => CheckConclusions.IsFailed(r.Conclusion)).Select(static r => r.Name) : checks.Failing).ToHashSet(StringComparer.Ordinal);
}
