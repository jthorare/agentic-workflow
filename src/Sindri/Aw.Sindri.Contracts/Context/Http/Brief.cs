namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>An issue's brief text, cleaned at the ingest boundary. Held in memory for the run, never written to a report.</summary>
/// <param name="Key">The issue key.</param>
/// <param name="Text">The title and description.</param>
public sealed record Brief(string Key, string Text)
{
    /// <inheritdoc />
    public override string ToString() => "Brief(hidden)";
}
