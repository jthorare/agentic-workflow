using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.NeedsYou;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Core.WaitingNotices;

namespace Aw.Sindri.Features.GetNeedsYou;

/// <summary>The human's rows that are read at request time and not folded from events: the setup rows (the repo step's failure and the MCP need), the unseen failed runs and the cards whose agent asks. A session gets only the asking agents of its own repo.</summary>
/// <param name="runs">The run store: failed runs the owner has not opened.</param>
/// <param name="scrubber">Scrubs the text a failed run's row shows.</param>
/// <param name="setup">The setup rows that are computed (the repo step's failure, the 'setup:mcp' need).</param>
/// <param name="asking">The cards whose agent asks now, by the rule the desk banner uses.</param>
/// <param name="clock">The time of the look.</param>
/// <param name="views">The cards that wait for a person to move them on.</param>
internal sealed class NeedsYouLiveRows(SetupNotices setup, IWorkflowRunStore runs, ITextScrubber scrubber, IAskingCards asking, TimeProvider clock, IViewReader views)
{
    /// <summary>The scrubber shared with the read-side row joins.</summary>
    internal ITextScrubber Scrubber { get; } = scrubber;

    /// <summary>The rows read now.</summary>
    /// <param name="caller">Who reads.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The rows, without those of a source that can't be read, and the launches of the agents the card rows speak of.</returns>
    public async ValueTask<(IReadOnlyList<NeedsYouRow> Rows, IReadOnlyList<LaunchId> Asking)> Read(CallerContext caller, CancellationToken cancellationToken)
    {
        var (cards, waiting) = await CardRows(caller, cancellationToken).ConfigureAwait(false);
        var stopped = caller.Class == CallerClass.Session ? [] : await StoppedCardRows.Read(views, Scrubber, cancellationToken).ConfigureAwait(false);
        return ([.. await SetupRows(cancellationToken).ConfigureAwait(false), .. await FailedRunRows(runs, Scrubber, cancellationToken).ConfigureAwait(false), .. cards, .. stopped.ExceptBy(cards.Select(static r => r.Id), static r => r.Id)], waiting);
    }

    // one row per card; a session reads its own repo's only
    private async ValueTask<(IReadOnlyList<NeedsYouRow> Rows, IReadOnlyList<LaunchId> Asking)> CardRows(CallerContext caller, CancellationToken cancellationToken)
    {
        var read = await asking.All(clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        if (read.IsError)
        {
            return ([], []);
        }

        var seen = read.Value.Where(a => caller.Class != CallerClass.Session || (a.Repo is { } repo && repo == caller.Repo)).ToList();
        var rows = seen.GroupBy(static a => a.Card.Card).Select(g => AgentAsksRows.Of([.. g.OrderBy(static a => a.Since)], Scrubber)).Where(static r => r.IsSuccess).Select(static r => r.Value);
        return ([.. rows], [.. seen.Select(static a => a.Launch).OfType<LaunchId>().Distinct()]);
    }

    /// <summary>The most failed-run rows one read shows, the newest first.</summary>
    internal const int FailedRunLimit = 200;

    /// <summary>The rows of the live runs that ended failed and are unseen (Home spec 2026-11-12 §3.2, E1).</summary>
    /// <param name="runs">The run store.</param>
    /// <param name="scrubber">Scrubs the text a row shows.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>One row per failed unseen run; empty when the store can't be read.</returns>
    internal static async ValueTask<IReadOnlyList<NeedsYouRow>> FailedRunRows(IWorkflowRunStore runs, ITextScrubber scrubber, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(scrubber);
        var failed = await runs.FailedUnseen(FailedRunLimit, cancellationToken).ConfigureAwait(false);
        return failed.IsError ? [] : [.. failed.Value.Select(run => NeedsYouRows.ForRunFailed(run, scrubber)).Where(static r => r.IsSuccess).Select(static r => r.Value)];
    }

    // The setup rows that are computed, not folded.
    private async ValueTask<IReadOnlyList<NeedsYouRow>> SetupRows(CancellationToken cancellationToken)
    {
        var repo = await setup.Repo(cancellationToken).ConfigureAwait(false);
        var mcp = await setup.Mcp(cancellationToken).ConfigureAwait(false);
        return [.. new[] { repo, mcp }.OfType<NeedsYouRow>()];
    }
}
