namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>The row after the reopen.</summary>
/// <param name="Key">The triage row's key.</param>
/// <param name="State">Open once the owner reopened a held question.</param>
public sealed record ReopenTriageResponse(string Key, TriageState State)
{
    /// <inheritdoc />
    public override string ToString() => "ReopenTriageResponse(hidden)";
}
