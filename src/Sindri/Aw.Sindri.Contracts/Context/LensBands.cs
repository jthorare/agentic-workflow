namespace Aw.Sindri.Contracts.Context;

/// <summary>The three bands.</summary>
/// <param name="Intent">Intent, as served.</param>
/// <param name="Product">Product, as served.</param>
/// <param name="Code">Code, as served.</param>
public sealed record LensBands(
    IntentBand Intent,
    ProductBand Product,
    CodeBand Code)
{
    /// <inheritdoc />
    public override string ToString() => "LensBands(hidden)";
}
