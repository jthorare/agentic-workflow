namespace Aw.Sindri.Contracts.Context;

/// <summary>The searched bands.</summary>
/// <param name="Intent">Intent, as served.</param>
/// <param name="Product">Product, as served.</param>
/// <param name="Code">Code, as served.</param>
public sealed record SearchedBands(
    SearchedBand Intent,
    SearchedBand Product,
    SearchedBand Code)
{
    /// <inheritdoc />
    public override string ToString() => "SearchedBands(hidden)";
}
