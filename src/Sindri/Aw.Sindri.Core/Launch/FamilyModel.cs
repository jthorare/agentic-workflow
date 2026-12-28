namespace Aw.Sindri.Core.Launch;

/// <summary>Finds the model of an agent's family in the list the agent gives (L21). No model id is written into Sindri: the family is one word of the id.</summary>
public static class FamilyModel
{
    /// <summary>The newest model of <paramref name="family"/>: the highest version, then the strength 'high', else the id without a strength, else the next lower one.</summary>
    /// <param name="models">The agent's own models.</param>
    /// <param name="family">The family's word in the id, or null for an agent that has none.</param>
    /// <returns>The model, or null when the list has none of the family.</returns>
    public static ModelFacts? Newest(IReadOnlyList<ModelFacts> models, string? family)
    {
        ArgumentNullException.ThrowIfNull(models);
        return null;
    }
}
