using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows;

internal sealed partial class ModelPicker
{
    // A model the step names: nothing to choose, but the limits a pick has hold for it too (issue 5696). A workflow file can be written by an agent; the cap and the pin were set by a person.
    private async Task<ModelPickOutcome> PickNamed(PickContext context, ModelPickSettings config, ModelTier floor, string named, CancellationToken cancellationToken)
    {
        var broken = config.Pin is { } pin && !string.Equals(pin, named, StringComparison.Ordinal)
            ? $"the profile pins this agent to '{pin}' (workflow.agent.pin)"
            : await BrokenLimit(context, config, floor, named, cancellationToken).ConfigureAwait(false);
        return broken is null
            ? await Record(context, Picked(context, named, ModelPickedBy.Constraint, [named], "named"), cancellationToken).ConfigureAwait(false)
            : new ModelPickOutcome(Model: null, NamedRefusal(context, named, broken));
    }

    // Why the floor or the cap keeps the named model out, or null. A name the agent doesn't list has no place among its models, so it can't be shown to be inside either.
    private async Task<string?> BrokenLimit(PickContext context, ModelPickSettings config, ModelTier floor, string named, CancellationToken cancellationToken)
    {
        var cap = string.Equals(config.Cap, named, StringComparison.Ordinal) ? null : config.Cap;
        if (floor == ModelTier.None && cap is null)
        {
            return null;
        }

        var ladder = ModelBands.Rank(config.Models ?? await catalog.ModelsOf(context.Agent, cancellationToken).ConfigureAwait(false));
        var selection = ModelCandidates.For(ladder, new ModelConstraints(floor, config.Cap));
        if (selection.Candidates.Any(c => string.Equals(c.Model.Slug, named, StringComparison.Ordinal)))
        {
            return null;
        }

        var rule = selection.Removed.FirstOrDefault(r => string.Equals(r.Model.Model.Slug, named, StringComparison.Ordinal))?.Constraint;
        var limit = floor != ModelTier.None && rule is not ModelConstraint.Cap
            ? "its text names risky work, which needs a strong model"
            : $"the profile's cap is '{config.Cap}' (workflow.agent.cap)";
        var unknown = rule is null ? $", and {context.Agent.Value} doesn't list '{named}', so Sindri can't compare it" : string.Empty;
        return $"{limit}{unknown}. Allowed: {(selection.Candidates.Count == 0 ? "none" : string.Join(", ", selection.Candidates.Select(static c => c.Model.Slug)))}";
    }

    private static Error NamedRefusal(PickContext context, string named, string why) =>
        SindriErrors.ModelNoneAllowed.With($"Step '{context.State}' names the model '{named}', but {why}. Fix: change the step's model or leave it empty, then run the step again.");
}
