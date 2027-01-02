using System.Globalization;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Judge;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows.Activities;

internal sealed partial class ModelPicker
{
    /// <summary>Applies graph model constraints and quota policy before a named choice or judge pick.</summary>
    /// <param name="request">The node launch request.</param>
    /// <param name="cancellationToken">Cancels the pick.</param>
    /// <returns>The picked model (null to keep the agent's default), or the refusal when no model is allowed.</returns>
    public async Task<ModelPickOutcome> PickForNode(LaunchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Node is not { } node || request.Step is not { } step)
        {
            return new ModelPickOutcome(Model: null);
        }

        var state = request.Skill?.Skill ?? node.Node.Value;
        var config = await NodeSettings(request.Agent, state, cancellationToken).ConfigureAwait(false);
        var context = NodeContext(request, node, step, state);
        var floor = request.OriginalFloor == ModelTier.Strong ? ModelTier.Strong : RiskFloors.FloorOf(context.Brief);
        var outcome = await PickNodeModel(request, context, config, floor, cancellationToken).ConfigureAwait(false);
        // why: the first session of a person's pick is closed by now, so a limit picks the model instead of failing the step
        return request.ModelPreferred && string.Equals(outcome.Refusal?.Code, SindriErrors.ModelNoneAllowed.Code, StringComparison.Ordinal)
            ? await PickNodeModel(request with { Step = step with { Model = null } }, context, config, floor, cancellationToken).ConfigureAwait(false)
            : outcome;
    }

    private async Task<ModelPickOutcome> PickNodeModel(LaunchRequest request, PickContext context, ModelPickSettings config,
        ModelTier floor, CancellationToken cancellationToken)
    {
        var preference = request.Step?.Model;
        if (request.Skill is null && quota?.Read(request.Agent) is { } limit)
        {
            var usage = await quota.Sample(request, limit, cancellationToken).ConfigureAwait(false);
            var models = config.Models ?? await catalog.ModelsOf(context.Agent, cancellationToken).ConfigureAwait(false);
            var allowed = ModelCandidates.For(ModelBands.Rank(models), new ModelConstraints(floor, config.Cap, config.Pin));
            var pick = usage.Choose(allowed.Candidates, floor, preference);
            if (pick.IsError)
            {
                return new ModelPickOutcome(Model: null, pick.Error);
            }

            if (pick.Value is { } constrained && !string.Equals(constrained, preference, StringComparison.Ordinal))
            {
                var reason = string.Equals(constrained, usage.Current, StringComparison.Ordinal) ? "prompt-cache" : "quota-stage";
                var choice = Picked(context, constrained, ModelPickedBy.Constraint, [constrained], reason);
                return await Record(context, choice, cancellationToken).ConfigureAwait(false);
            }

            config = config with { Models = models };
        }

        return await ResolveNode(context, config, floor, preference, cancellationToken).ConfigureAwait(false);
    }

    private async Task<ModelPickOutcome> ResolveNode(PickContext context, ModelPickSettings config, ModelTier floor,
        string? preference, CancellationToken cancellationToken)
    {
        if (preference is { } named)
        {
            return await PickNamed(context, config, floor, named, cancellationToken).ConfigureAwait(false);
        }

        if (config.PickOn)
        {
            return await PickNodeWithSettings(context, config, floor, cancellationToken).ConfigureAwait(false);
        }

        return floor == ModelTier.None ? new ModelPickOutcome(Model: null) : await PickNodeAtFloor(context, floor, cancellationToken).ConfigureAwait(false);
    }

    // With the pick off the agent runs its own default, except under a risk floor: the cheapest model at or above the floor, as the legacy step path does for a step's floor.
    private async Task<ModelPickOutcome> PickNodeAtFloor(PickContext context, ModelTier floor, CancellationToken cancellationToken)
    {
        var models = await catalog.ModelsOf(context.Agent, cancellationToken).ConfigureAwait(false);
        if (models.Count > 0 && ModelCandidates.For(ModelBands.Rank(models), new ModelConstraints(floor)).Candidates is [{ } cheapest, ..])
        {
            return await Record(context, Picked(context, cheapest.Model.Slug, ModelPickedBy.Constraint, [cheapest.Model.Slug], "risk-floor"), cancellationToken).ConfigureAwait(false);
        }

        return UnknownFloor();
    }

    private static ModelPickOutcome UnknownFloor() =>
        new(Model: null, SindriErrors.ModelNoneAllowed.With("This step needs a strong model, but the agent lists none. Check the profile before retrying."));

    private async Task<ModelPickSettings> NodeSettings(AgentId agent, string state, CancellationToken cancellationToken) =>
        await settings.PickEnabled(cancellationToken).ConfigureAwait(false)
            ? await settings.For(agent, state, cancellationToken).ConfigureAwait(false)
            : ModelPickSettings.Off;

    private async Task<ModelPickOutcome> PickNodeWithSettings(PickContext context, ModelPickSettings config, ModelTier floor, CancellationToken cancellationToken)
    {
        var models = config.Models ?? await catalog.ModelsOf(context.Agent, cancellationToken).ConfigureAwait(false);
        var ladder = ModelBands.Rank(models);
        if (ladder.Count == 0)
        {
            return floor == ModelTier.None
                ? await Record(context, Picked(context, model: null, ModelPickedBy.Default, []), cancellationToken).ConfigureAwait(false)
                : UnknownFloor();
        }

        var selection = ModelCandidates.For(ladder, new ModelConstraints(floor, config.Cap, config.Pin));
        return await ResolveSelection(context, config, selection, cancellationToken).ConfigureAwait(false);
    }

    private static PickContext NodeContext(LaunchRequest request, NodeRunAddress node, StepArgs step, string state)
    {
        var block = request.Skill is not null ? "run_skill" : "run_agent";
        IReadOnlyList<PickFileText> files = step.Facts is null
            ? []
            : [.. step.Facts.Select(static f => new PickFileText(f.Key, f.Value))];
        return new(
            request.Launch,
            request.Item,
            request.Instance ?? NodeInstance(request.Item, node),
            state,
            request.Run?.Number ?? 0,
            request.Agent,
            block + " " + state,
            Kind(state),
            request.Task?.Brief ?? step.Brief ?? string.Empty,
            files,
            Recipe: null,
            RecipeVersion: 0,
            Previous: null);
    }

    private static InstanceAddress NodeInstance(ItemId item, NodeRunAddress node)
    {
        var slug = InstanceAddress.LinkedId(node.Workflow.Value);
        var recipe = slug is { Length: > 0 } && char.IsAsciiLetterLower(slug[0])
            ? slug
            : slug is { Length: > 0 } ? "wf-" + slug : "wf";
        return InstanceAddress.From(string.Create(CultureInfo.InvariantCulture, $"{item.Value}/{recipe}/{node.Run.Occurrence}"));
    }
}
