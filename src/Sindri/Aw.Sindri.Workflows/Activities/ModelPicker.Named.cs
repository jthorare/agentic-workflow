using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

internal sealed partial class ModelPicker
{
    // A model the step names: nothing to choose, but the limits a pick has hold for it too (issue 5696). A workflow file can be written by an agent; the cap and the pin were set by a person.
    private async Task<ModelPickOutcome> PickNamed(PickContext context, ModelPickSettings config, ModelTier floor, string named, CancellationToken cancellationToken)
    {
        var limits = Limits(config, floor, named);
        if (limits.Count > 0)
        {
            var ladder = ModelBands.Rank(config.Models ?? await catalog.ModelsOf(context.Agent, cancellationToken).ConfigureAwait(false));
            var allowed = ModelCandidates.For(ladder, new ModelConstraints(floor, config.Cap, config.Pin)).Candidates.Select(static c => c.Model.Slug).ToList();
            if (!allowed.Contains(named, StringComparer.Ordinal))
            {
                var listed = ladder.Any(m => string.Equals(m.Model.Slug, named, StringComparison.Ordinal));
                return new ModelPickOutcome(Model: null, NamedRefusal(context, (named, listed), limits, allowed));
            }
        }

        return await Record(context, Picked(context, named, ModelPickedBy.Constraint, [named], "named"), cancellationToken).ConfigureAwait(false);
    }

    // Every limit in force when the name alone does not meet them all; none when it does: no risky work, and the cap and the pin are absent or are this very model.
    private static List<string> Limits(ModelPickSettings config, ModelTier floor, string named)
    {
        var risky = floor != ModelTier.None;
        if (!risky && Meets(config.Cap, named) && Meets(config.Pin, named))
        {
            return [];
        }

        string?[] limits =
        [
            risky ? "risky work in the step's text needs a strong model" : null,
            config.Cap is { } cap ? $"the profile's cap is '{cap}' (workflow.agent.cap)" : null,
            config.Pin is { } pin ? $"the profile's pin is '{pin}' (workflow.agent.pin)" : null,
        ];
        return [.. limits.OfType<string>()];
    }

    private static bool Meets(string? limit, string named) => limit is null || string.Equals(limit, named, StringComparison.Ordinal);

    // SND-MODEL-003 with every limit, so the fix it offers holds for all of them at once.
    private static Error NamedRefusal(PickContext context, (string Name, bool Listed) model, List<string> limits, List<string> allowed)
    {
        var unlisted = model.Listed ? string.Empty : $" {context.Agent.Value} doesn't list '{model.Name}', so Sindri can't compare it with them.";
        var fix = allowed.Count > 0
            ? $"name one of these: {string.Join(", ", allowed)}"
            : $"no model that {context.Agent.Value} lists meets the limits, so change a limit in the profile or the step's text";
        return SindriErrors.ModelNoneAllowed.With($"Step '{context.State}' names the model '{model.Name}', which is outside its limits: {string.Join("; ", limits)}.{unlisted} Fix: {fix}; then run the step again.");
    }
}
