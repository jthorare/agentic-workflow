namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>A count out of a total. With no total the value is null (not measured), never 0.</summary>
/// <param name="Hits">The numerator.</param>
/// <param name="Total">The denominator.</param>
/// <param name="Value">The fraction the server measured, rounded to four decimal places.</param>
public sealed record Ratio(int Hits, int Total, double? Value);
