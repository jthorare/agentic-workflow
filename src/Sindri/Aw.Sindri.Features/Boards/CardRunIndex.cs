using System.Collections.Frozen;
using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Views;

namespace Aw.Sindri.Features.Boards;

/// <summary>
/// The workflow runs of every card (issue 6000). A board read and a card read each need the runs of a few cards, and the workflow-runs view holds every run ever made,
/// so the rows are read and their triggers parsed once, then kept while the view's mark stays the same (<see cref="KeptViewRead{T}"/>).
/// Which runs started an agent is kept the same way, from the launches. Nothing here is older than the views.
/// </summary>
internal sealed class CardRunIndex
{
    private readonly KeptViewRead<CardRunLookup> _runs = new(ViewNames.WorkflowRuns, Fresh);
    private readonly KeptViewRead<FrozenSet<string>> _withAgent = new(ViewNames.Launches, FreshWithAgent);

    /// <summary>The runs of every card.</summary>
    /// <param name="views">The workflow-runs view.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The runs by card, or the error of a read.</returns>
    internal ValueTask<Result<CardRunLookup>> Read(IViewReader views, CancellationToken cancellationToken) => _runs.Read(views, cancellationToken);

    /// <summary>The ids of the runs that started an agent, whether it still works or not.</summary>
    /// <param name="views">The launches view.</param>
    /// <param name="cancellationToken">Cancels the reads.</param>
    /// <returns>The run ids, or the error of a read.</returns>
    internal ValueTask<Result<FrozenSet<string>>> WithAgent(IViewReader views, CancellationToken cancellationToken) => _withAgent.Read(views, cancellationToken);

    /// <summary>The runs of every card, read from the view now and not kept.</summary>
    /// <param name="views">The workflow-runs view.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The runs by card, or the read's error.</returns>
    internal static async ValueTask<Result<CardRunLookup>> Fresh(IViewReader views, CancellationToken cancellationToken)
    {
        var listed = await views.List<WorkflowRunRow>(ViewNames.WorkflowRuns, cancellationToken).ConfigureAwait(false);
        if (listed.IsError)
        {
            return listed.Error;
        }

        var byCard = new Dictionary<string, List<WorkflowRunRow>>(StringComparer.Ordinal);
        foreach (var run in listed.Value)
        {
            if (string.Equals(run.Mode, WorkflowRunMode.Test, StringComparison.Ordinal) || CardBoundRun.CardOf(run.Trigger) is not { } card)
            {
                continue;
            }

            if (!byCard.TryGetValue(card.Value, out var runs))
            {
                runs = [];
                byCard[card.Value] = runs;
            }

            runs.Add(run);
        }

        return new CardRunLookup(byCard, byCard.Values.SelectMany(StepRuns).ToHashSet(StringComparer.Ordinal));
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
