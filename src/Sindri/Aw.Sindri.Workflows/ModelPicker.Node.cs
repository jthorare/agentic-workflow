using System.Globalization;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Judge;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Infrastructure.Workflows;

internal sealed partial class ModelPicker
{
    /// <summary>Picks the model for a graph node launch ('run_agent' or 'run_skill') when the launch names no model and 'workflow.agent.pick' is on.</summary>
    /// <param name="request">The node launch request.</param>
    /// <param name="cancellationToken">Cancels the pick.</param>
    /// <returns>The picked model (null to keep the agent's default), or the refusal when no model is allowed.</returns>
    public async Task<ModelPickOutcome> PickForNode(LaunchRequest request, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Node is not { } node || request.Step is not { Model: null } step)
        {
            return new ModelPickOutcome(request.Step?.Model);
        }

        var state = request.Skill?.Skill ?? node.Node.Value;
        var config = await NodeSettings(request.Agent, state, cancellationToken).ConfigureAwait(false);
        return config.PickOn
            ? await PickNodeWithSettings(NodeContext(request, node, step, state), config, cancellationToken).ConfigureAwait(false)
            : new ModelPickOutcome(Model: null);
    }

    private async Task<ModelPickSettings> NodeSettings(AgentId agent, string state, CancellationToken cancellationToken) =>
        await settings.PickEnabled(cancellationToken).ConfigureAwait(false)
            ? await settings.For(agent, state, cancellationToken).ConfigureAwait(false)
            : ModelPickSettings.Off;

    private async Task<ModelPickOutcome> PickNodeWithSettings(PickContext context, ModelPickSettings config, CancellationToken cancellationToken)
    {
        var models = config.Models ?? await catalog.ModelsOf(context.Agent, cancellationToken).ConfigureAwait(false);
        var ladder = ModelBands.Rank(models);
        if (ladder.Count == 0)
        {
            return await Record(context, Picked(context, model: null, ModelPickedBy.Default, []), cancellationToken).ConfigureAwait(false);
        }

        var selection = ModelCandidates.For(ladder, new ModelConstraints(ModelTier.None, config.Cap, config.Pin));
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
