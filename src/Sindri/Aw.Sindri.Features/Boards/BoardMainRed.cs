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
/// passes one of them the agent gets the line and the card says that. A first look that does not know the base's checks wakes; a card that waits already goes on
/// waiting then. After the step's twelve hours the card says that nobody was told.
/// </summary>
/// <param name="bases">The base tips' checks.</param>
/// <param name="store">The ledger, for the card's line.</param>
/// <param name="runs">When the asking run started.</param>
/// <param name="clock">Says how long it has asked.</param>
internal sealed class BoardMainRed(BoardBaseChecks bases, BoardBindings store, IWorkflowRunStore runs, TimeProvider clock)
{
    /// <summary>
    /// Whether every failed check of the head also fails on the base branch's tip; null when that is not known (no branch, no answer, still running, cancelled).
    /// The tip is read by the branch's name: the base commit a pull request records does not move with the branch. Only the names are compared.
    /// </summary>
    internal async ValueTask<bool?> FailsToo(string link, PullView pull, CancellationToken cancellationToken)
    {
        var failed = Failed(pull.Checks);
        if (failed.Count == 0)
        {
            return false;
        }

        if (pull.Base is not { Length: > 0 } branch)
        {
            return null;
        }

        var read = await bases.Of(link, branch, cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return null;
        }

        var there = Failed(read.Value);
        if (failed.IsSubsetOf(there))
        {
            return true;
        }

        // why: one check that is known not to fail on the base is enough to wake
        return failed.Any(name => !there.Contains(name) && Ended(read.Value, name)) ? false : null;
    }

    // true when the base's check of this name ran to its end, or the base ran all its checks and has none of this name
    private static bool Ended(PullChecks checks, string name)
    {
        var named = checks.Runs?.Where(r => string.Equals(r.Name, name, StringComparison.Ordinal)).ToList() ?? [];
        return named.Count > 0
            ? named.TrueForAll(static r => r.Conclusion is "success" or "neutral" or "skipped")
            : checks is { Pending: 0, State: not PullChecksState.None };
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
    internal async ValueTask<Result<bool>> Say(BoardWakeAsk ask, BoardCardId card, bool? failsToo, CancellationToken cancellationToken)
    {
        var waited = failsToo == true ? Results.Success(value: true) : await Waits(ask.Pr, ask.HeadSha, card, cancellationToken).ConfigureAwait(false);
        if (waited.IsError || !waited.Value)
        {
            return waited;
        }

        var holds = failsToo ?? true;
        var reason = holds ? await Holding(ask.Run, cancellationToken).ConfigureAwait(false) : BoardAutoMoveReasons.MainRedOver;
        if (reason.IsError)
        {
            return reason.Error;
        }

        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var entry = store.Events.Entry(EventTypes.BoardBindingSettled, new BoardBindingSettled(card, Moved: false, reason.Value), Key(reason.Value, ask.Pr, ask.HeadSha, card));
        var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : holds;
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
