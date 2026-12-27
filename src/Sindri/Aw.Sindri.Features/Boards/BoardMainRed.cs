using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// A red pull request whose base branch fails the same checks wakes nobody (issue 6950): the card says so in one line, and the run asks again. Once the base
/// passes one of them, or its checks are not known, the agent gets the line and the card says that.
/// </summary>
/// <param name="bases">The base tips' checks.</param>
/// <param name="store">The ledger, for the card's line.</param>
internal sealed class BoardMainRed(BoardBaseChecks bases, BoardBindings store)
{
    /// <summary>Whether every failed check of the head also fails on the base tip. Not known (no tip, no answer, still running, cancelled) is no.</summary>
    internal async ValueTask<bool> FailsToo(string link, PullView pull, CancellationToken cancellationToken)
    {
        var failed = Failed(pull.Checks);
        if (failed.Count == 0 || pull.BaseSha is not { Length: > 0 } tip)
        {
            return false;
        }

        var read = await bases.Of(link, tip, cancellationToken).ConfigureAwait(false);
        return read.IsSuccess && string.Equals(read.Value.Sha, tip, StringComparison.Ordinal) && failed.IsSubsetOf(Failed(read.Value));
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

    /// <summary>Writes the card's line: it waits for the base branch, or, after that, its agent is told now. A head is written once each way.</summary>
    internal async ValueTask<Result<Unit>> Say(BoardWakeAsk ask, BoardCardId card, bool failsToo, CancellationToken cancellationToken)
    {
        var waits = failsToo ? Results.Success(value: true) : await Waits(ask.Pr, ask.HeadSha, card, cancellationToken).ConfigureAwait(false);
        if (waits.IsError || !waits.Value)
        {
            return waits.IsError ? waits.Error : Unit.Value;
        }

        if (store.Held.Current is not { } grant)
        {
            return BoardBindings.NotRunning();
        }

        var reason = failsToo ? BoardAutoMoveReasons.MainRed : BoardAutoMoveReasons.MainRedOver;
        var entry = store.Events.Entry(EventTypes.BoardBindingSettled, new BoardBindingSettled(card, Moved: false, reason), Key(reason, ask.Pr, ask.HeadSha, card));
        var appended = await store.Ledger.Append(entry, grant, cancellationToken).ConfigureAwait(false);
        return appended.IsError ? appended.Error : Unit.Value;
    }

    private static string Key(string reason, string pr, string head, BoardCardId card) => $"board.wake.{reason}:{pr}:{head}:{card.Value}";

    private static HashSet<string> Failed(PullChecks checks) =>
        (checks.Runs is { } runs ? runs.Where(static r => CheckConclusions.IsFailed(r.Conclusion)).Select(static r => r.Name) : checks.Failing).ToHashSet(StringComparer.Ordinal);
}
