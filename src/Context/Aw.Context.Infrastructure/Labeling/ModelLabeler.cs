using Aw.Context.Core.Extract;
using Aw.Context.Core.Models;
using Aw.Context.Core.Trust;
using Aw.Kernel;

namespace Aw.Context.Infrastructure.Labeling;

/// <summary>
/// Names clusters with a model through <see cref="IModelPort"/>, within a token cap (SND-CONTEXT-042 when the cap is reached before any cluster is named). It sends file paths only, scrubbed, in packs sized for the smallest prompt budget of the labeling route
/// (<see cref="LabelGenerator"/>); what comes back is untrusted text, so a label is cleaned (control characters, runs of spaces, 60 characters) and only an id that was asked about is kept. A model error or the cap after some packs answered keeps their labels and
/// marks the pass incomplete; before any answer it is the error.
/// </summary>
/// <param name="model">The model port.</param>
/// <param name="scrubbers">Builds the scrubbers the prompt passes through.</param>
/// <param name="choice">The Jev pick (spec §6), or null when the host has none: the pass then asks for one label per cluster.</param>
/// <param name="budget">The smallest prompt budget of the labeling route (spec §6.2), or null for the wide one.</param>
internal sealed class ModelLabeler(IModelPort model, IScrubberFactory scrubbers, IChoicePort? choice = null, IModelPromptBudget? budget = null) : ILabeler
{
    public async ValueTask<Result<LabelPass>> Label(IReadOnlyList<FileCluster> clusters, IReadOnlyList<ScrubPattern> extraPatterns, int maxTokens, LabelOptions? options, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(clusters);
        var built = scrubbers.For(extraPatterns);
        if (built.IsError)
        {
            return built.Error;
        }

        var promptBudget = (budget is null ? null : await budget.For(ModelPurpose.Labeling, cancellationToken).ConfigureAwait(false)) ?? PromptBudget.Wide;
        var (candidates, skipped) = await Candidates(options, cancellationToken).ConfigureAwait(false);
        var generator = new LabelGenerator(model, built.Value.Egress, promptBudget, candidates, scrubLabels: candidates > 1);
        var (generated, owed) = await Generate(generator, clusters, maxTokens, cancellationToken).ConfigureAwait(false);
        if (generated.IsError)
        {
            return generated.Error;
        }

        var step = generated.Value;
        if (candidates > 1 && choice is not null && Picks(step, owed))
        {
            var picked = await new LabelPicker(choice, built.Value.Egress).Pick(clusters, step.Named, (step.Spent, maxTokens), cancellationToken).ConfigureAwait(false);
            return picked with { Complete = step.Complete, Unavailable = step.Unavailable };
        }

        return Named(step, quiet: skipped && step is { Complete: true, Unavailable: null }, clusters.Count);
    }

    // The model is asked only about clusters that come with no names; an earlier pass named the others ('Owed': the pick still owes them), and a failed call keeps those.
    private static async ValueTask<(Result<Generated> Step, bool Owed)> Generate(LabelGenerator generator, IReadOnlyList<FileCluster> clusters, int maxTokens, CancellationToken cancellationToken)
    {
        var known = clusters.Where(static c => c.Candidates.Count > 0).Select(static c => (Cluster: c, Labels: c.Candidates.ToList())).ToList();
        var generated = await generator.Generate([.. clusters.Where(static c => c.Candidates.Count == 0)], maxTokens, cancellationToken).ConfigureAwait(false);
        if (known.Count == 0)
        {
            Result<Generated> fresh = generated is { IsError: false, Value.CapError: { } over } ? over : generated;
            return (fresh, false);
        }

        // With names in hand the pass goes on: a cap error stays as its note, beside the tokens spent.
        var step = generated.IsError ? new Generated([], Complete: false, Unavailable: null, Spent: 0) : generated.Value;
        return (step with { Named = [.. step.Named, .. known], Unavailable = step.CapError?.Message ?? step.Unavailable }, true);
    }

    // The pick runs on a whole generate step, on one the token cap stopped and for names an earlier pass left; otherwise after a failed call or with no model there is none.
    private static bool Picks(Generated step, bool owed) => owed || step.Capped || step is { Complete: true, Unavailable: null };

    // The port is asked once a pass. With the pick on but no call able to go out (no key), candidates nobody can pick from would cost the model several times the tokens, so it names one label per cluster.
    private async ValueTask<(int Candidates, bool Skipped)> Candidates(LabelOptions? options, CancellationToken cancellationToken)
    {
        if (choice is null || options is not { Pick: true })
        {
            return (1, false);
        }

        return await choice.Unavailable(ChoiceKind.Labeling, cancellationToken).ConfigureAwait(false) is null ? (options.Candidates, false) : (1, true);
    }

    // A pick that could not be asked reports as it always did: how each label was chosen, and no degradation ('off' and 'no-key' are quiet).
    private static LabelPass Named(Generated generated, bool quiet, int clusterCount)
    {
        var labels = generated.Named.Select(static n => new ClusterLabel(n.Cluster.Id, n.Labels[0])).ToList();
        return new(labels, generated.Complete, generated.Unavailable) { Spent = generated.Spent, Chosen = quiet ? new LabelHow(0, labels.Count, clusterCount - labels.Count) : null };
    }
}
