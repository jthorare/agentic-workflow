namespace Aw.Sindri.Contracts.Context;

/// <summary>One source the answer searched.</summary>
/// <param name="Id">Id, as served.</param>
/// <param name="State">State, as served.</param>
/// <param name="Reason">Reason, as served.</param>
/// <param name="Code">Code, as served.</param>
/// <param name="AsOf">AsOf, as served.</param>
public sealed record SearchedSource(
    string Id,
    string State,
    string? Reason,
    string? Code,
    DateTimeOffset? AsOf)
{
    /// <inheritdoc />
    public override string ToString() => "SearchedSource(hidden)";
}
