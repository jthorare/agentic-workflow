using Aw.Kernel;

namespace Aw.Sindri.Core.Launch.Argv;

/// <summary>Checks a picked model against the agent's own list.</summary>
public static class ListedModels
{
    /// <summary>The arguments that start the agent with the model.</summary>
    /// <param name="agent">The agent.</param>
    /// <param name="model">The model's id.</param>
    /// <returns>The arguments, or why the agent takes none or not this one.</returns>
    public static Result<IReadOnlyList<string>> Arguments(AgentEntry agent, string model) =>
        StepForms.Arguments(agent, new StepArgs(model, Policy: null, new StepRef(string.Empty, string.Empty)), policyFilePath: null);

    /// <summary>Why the agent can't run the model.</summary>
    /// <param name="models">Each agent's models.</param>
    /// <param name="agent">The agent.</param>
    /// <param name="model">The picked model's id.</param>
    /// <param name="cancellationToken">Cancels the read.</param>
    /// <returns>The refusal, or null. A list that can't be read refuses nothing: the agent itself says so.</returns>
    public static async ValueTask<Error?> Refusal(IModelCatalog models, AgentEntry agent, string model, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(models);
        ArgumentNullException.ThrowIfNull(agent);
        var form = Arguments(agent, model);
        if (form.IsError)
        {
            return form.Error;
        }

        var listed = await models.ModelsOf(agent.Id, cancellationToken).ConfigureAwait(false);
        return listed.Count == 0 || listed.Any(m => string.Equals(m.Slug, model, StringComparison.Ordinal))
            ? null
            : SindriErrors.InvalidInput.With($"{agent.Label} doesn't list the model '{model}' (fix: pick one of its models)");
    }
}
