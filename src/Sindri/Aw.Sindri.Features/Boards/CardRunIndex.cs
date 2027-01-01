using System.Collections.Frozen;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Registration;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The workflow runs of every card (issue 6000, issue 6286): runs whose trigger names a card and runs linked to a card by hand in board card history.
/// Workflow runs and board-card run links are cached independently by each view's mark (<see cref="KeptViewRead{T}"/>), so card moves or edits never re-read
/// the workflow-runs view, and unchanged reads reuse the combined <see cref="CardRunLookup"/>.
/// Which runs started an agent is kept the same way, from the launches. Nothing here is older than the views.
/// </summary>
[AwService(AwServiceLifetime.Singleton)]
internal sealed class CardRunIndex
{
    private readonly KeptViewRead<IReadOnlyList<WorkflowRunRow>> _runs = new(ViewNames.WorkflowRuns, FreshRuns);
    private readonly KeptViewRead<Dictionary<string, List<string>>> _links = new(ViewNames.BoardCardHistory, FreshLinks);
    private readonly KeptViewRead<FrozenSet<string>> _withAgent = new(ViewNames.Launches, FreshWithAgent);
    private Memo? _memo;

    /// <summary>The runs of every card.</summary>
    /// <param name="views">The workflow-runs and board-card-history views.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The runs by card, or the error of a read.</returns>
    internal async ValueTask<Result<CardRunLookup>> Read(IBoardViewReader views, CancellationToken cancellationToken)
    {
        var runs = await _runs.Read(views, cancellationToken).ConfigureAwait(false);
        if (runs.IsError)
        {
            return runs.Error;
        }

        var links = await _links.Read(views, cancellationToken).ConfigureAwait(false);
        if (links.IsError)
        {
            return links.Error;
        }

        if (Volatile.Read(ref _memo) is { } memo && ReferenceEquals(memo.Runs, runs.Value) && ReferenceEquals(memo.Links, links.Value))
        {
            return memo.Lookup;
        }

        var lookup = Index(runs.Value, links.Value);
        Volatile.Write(ref _memo, new Memo(runs.Value, links.Value, lookup));
        return lookup;
    }

    /// <summary>The ids of the runs that started an agent, whether it still works or not.</summary>
    /// <param name="views">The launches view.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The run ids, or the error of a read.</returns>
    internal ValueTask<Result<FrozenSet<string>>> WithAgent(IBoardViewReader views, CancellationToken cancellationToken) =>
        _withAgent.Read(views, cancellationToken);

    /// <summary>The runs of every card, read from the views now and not kept.</summary>
    /// <param name="views">The workflow-runs and board-card-history views.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The runs by card, or the read's error.</returns>
    internal static async ValueTask<Result<CardRunLookup>> Fresh(IBoardViewReader views, CancellationToken cancellationToken)
    {
        var listed = await FreshRuns(views, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var linked = await FreshLinks(views, cancellationToken).ConfigureAwait(false);
        return linked.IsError ? linked.Error : Index(listed.Value, linked.Value);
    }

    private static ValueTask<Result<IReadOnlyList<WorkflowRunRow>>> FreshRuns(IBoardViewReader views, CancellationToken cancellationToken) =>
        views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken);

    private static async ValueTask<Result<Dictionary<string, List<string>>>> FreshLinks(IBoardViewReader views, CancellationToken cancellationToken)
    {
        var history = await views.List<BoardCardHistoryRow>(ViewNames.BoardCardHistory, cancellationToken).ConfigureAwait(false);
        return history.IsError ? history.Error : LinkedRuns(history.Value);
    }

    private static CardRunLookup Index(IReadOnlyList<WorkflowRunRow> listed, Dictionary<string, List<string>> linked)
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

        AttachLinked(byCard, seen, live, linked);
        return new CardRunLookup(byCard, HiddenSteps(byCard), linked);
    }

    // why: step hiding is per card so a called run linked to a second card without its caller stays shown there
    private static Dictionary<string, HashSet<string>> HiddenSteps(Dictionary<string, List<WorkflowRunRow>> byCard)
    {
        var hidden = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);
        foreach (var (card, runs) in byCard)
        {
            var steps = StepRuns(runs).ToHashSet(StringComparer.Ordinal);
            if (steps.Count > 0)
            {
                hidden[card] = steps;
            }
        }

        return hidden;
    }

    private sealed record Memo(IReadOnlyList<WorkflowRunRow> Runs, Dictionary<string, List<string>> Links, CardRunLookup Lookup);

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
    internal static async ValueTask<Result<FrozenSet<string>>> FreshWithAgent(IBoardViewReader views, CancellationToken cancellationToken)
    {
        var listed = await views.List<LaunchRow>(ViewNames.Launches, cancellationToken).ConfigureAwait(false);
        return listed.IsError
            ? listed.Error
            : listed.Value.Where(static l => l.StartedProcess).Select(static l => l.Step.Run).OfType<string>().ToFrozenSet(StringComparer.Ordinal);
    }
}
