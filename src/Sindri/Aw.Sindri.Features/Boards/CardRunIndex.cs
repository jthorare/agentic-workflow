using System.Collections.Frozen;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The workflow runs of every card (issue 6000, issue 6286): runs whose trigger names a card and runs linked to a card by hand in board card history.
/// A board read and a card read each need the runs of a few cards, and the workflow-runs view holds every run ever made, so the rows are read and parsed once,
/// then kept while the workflow-runs and board-card-history marks stay the same (<see cref="KeptViewRead{T}"/>).
/// Which runs started an agent is kept the same way, from the launches. Nothing here is older than the views.
/// </summary>
internal sealed class CardRunIndex
{
    private readonly KeptViewRead<CardRunLookup> _runs = new(Fresh, ViewNames.WorkflowRuns, ViewNames.BoardCardHistory);
    private readonly KeptViewRead<FrozenSet<string>> _withAgent = new(FreshWithAgent, ViewNames.Launches);

    /// <summary>The runs of every card.</summary>
    /// <param name="views">The workflow-runs and board-card-history views.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The runs by card, or the error of a read.</returns>
    internal ValueTask<Result<CardRunLookup>> Read(IViewReader views, CancellationToken cancellationToken) => _runs.Read(views, cancellationToken);

    /// <summary>The ids of the runs that started an agent, whether it still works or not.</summary>
    /// <param name="views">The launches view.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The run ids, or the error of a read.</returns>
    internal ValueTask<Result<FrozenSet<string>>> WithAgent(IViewReader views, CancellationToken cancellationToken) => _withAgent.Read(views, cancellationToken);

    /// <summary>The runs of every card, read from the views now and not kept.</summary>
    /// <param name="views">The workflow-runs and board-card-history views.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The runs by card, or the read's error.</returns>
    internal static async ValueTask<Result<CardRunLookup>> Fresh(IViewReader views, CancellationToken cancellationToken)
    {
        var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var history = await views.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, cancellationToken).ConfigureAwait(false);
        if (history.IsError)
        {
            return history.Error;
        }

        return Index(listed.Value, history.Value);
    }

    private static CardRunLookup Index(IReadOnlyList<WorkflowRunRow> listed, IReadOnlyList<BoardCardHistoryRow> history)
    {
        var byCard = new Dictionary<string, List<WorkflowRunRow>>(StringComparer.Ordinal);
        var seen = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        var live = new Dictionary<string, WorkflowRunRow>(StringComparer.Ordinal);
        foreach (var run in listed)
        {
            if (string.Equals(run.Mode, WorkflowRunMode.Test, StringComparison.Ordinal))
            {
                continue;
            }

            live[run.Id.Value] = run;
            if (CardBoundRun.CardOf(run.Trigger) is { } card)
            {
                Add(byCard, seen, card.Value, run);
            }
        }

        var linked = LinkedRuns(history);
        AttachLinked(byCard, seen, live, linked);
        return new CardRunLookup(byCard, byCard.Values.SelectMany(StepRuns).ToHashSet(StringComparer.Ordinal), linked);
    }

    private static void AttachLinked(
        Dictionary<string, List<WorkflowRunRow>> byCard,
        Dictionary<string, HashSet<string>> seen,
        Dictionary<string, WorkflowRunRow> live,
        Dictionary<string, List<string>> linked)
    {
        foreach (var (runId, cards) in linked)
        {
            if (!live.TryGetValue(runId, out var run))
            {
                continue;
            }

            foreach (var card in cards)
            {
                Add(byCard, seen, card, run);
            }
        }
    }

    private static Dictionary<string, List<string>> LinkedRuns(IReadOnlyList<BoardCardHistoryRow> history)
    {
        var byRun = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        foreach (var line in history)
        {
            if (!IsRunLink(line))
            {
                continue;
            }

            var runId = BoardCardTarget.Reference(line.Target!);   // why: IsRunLink checks IsHold(), which requires a non-null target
            if (!byRun.TryGetValue(runId, out var cards))
            {
                cards = [];
                byRun[runId] = cards;
            }

            if (!cards.Contains(line.Card.Value, StringComparer.Ordinal))
            {
                cards.Add(line.Card.Value);
            }
        }

        return byRun;
    }

    private static bool IsRunLink(BoardCardHistoryRow line) =>
        line.IsHold() && string.Equals(BoardCardTarget.Kind(line.Target!), nameof(BoardCardLinkKind.Run), StringComparison.OrdinalIgnoreCase);   // why: IsHold() checks Target != null

    private static void Add(Dictionary<string, List<WorkflowRunRow>> byCard, Dictionary<string, HashSet<string>> seen, string card, WorkflowRunRow run)
    {
        if (!seen.TryGetValue(card, out var ids))
        {
            ids = new HashSet<string>(StringComparer.Ordinal);
            seen[card] = ids;
        }

        if (!ids.Add(run.Id.Value))
        {
            return;
        }

        if (!byCard.TryGetValue(card, out var runs))
        {
            runs = [];
            byCard[card] = runs;
        }

        runs.Add(run);
    }

    // why: a called run that ended while its caller ran is a step of the caller; one that ends after it speaks for itself.
    private static IEnumerable<string> StepRuns(List<WorkflowRunRow> runs)
    {
        var byId = runs.ToDictionary(static r => r.Id.Value, StringComparer.Ordinal);
        return runs
            .Where(r => r.EndedAt is { } ended && Caller(r.Trigger) is { } caller && byId.TryGetValue(caller, out var parent) && (parent.EndedAt is not { } over || ended <= over))
            .Select(static r => r.Id.Value);
    }

    private static string? Caller(string trigger) =>
        JsonNode.Parse(trigger) is JsonObject parsed && parsed["parentRun"] is JsonValue value && value.TryGetValue<string>(out var run) ? run : null;

    /// <summary>The ids of the runs that started an agent, read from the view now and not kept.</summary>
    /// <param name="views">The launches view.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The run ids, or the read's error.</returns>
    internal static async ValueTask<Result<FrozenSet<string>>> FreshWithAgent(IViewReader views, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        return listed.IsError
            ? listed.Error
            : listed.Value.Where(static l => l.StartedProcess).Select(static l => l.Step.Run).OfType<string>().ToFrozenSet(StringComparer.Ordinal);
    }
}
