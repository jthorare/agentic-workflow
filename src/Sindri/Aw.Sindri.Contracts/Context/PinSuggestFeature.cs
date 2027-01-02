namespace Aw.Sindri.Contracts.Context;

/// <summary>One feature a search found.</summary>
/// <param name="Key">The feature's key.</param>
/// <param name="Label">Its label.</param>
public sealed record PinSuggestFeature(string Key, string Label)
{
    /// <inheritdoc />
    public override string ToString() => "PinSuggestFeature(hidden)";
}
