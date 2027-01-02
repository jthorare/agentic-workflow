namespace Aw.Sindri.Contracts.Linear;

/// <summary>The body of POST /sindri/linear/connection/teams. The key is held in memory by Sindri for one query and never logged.</summary>
/// <param name="Key">The read key.</param>
public sealed record LinearTeamsBody(string Key)
{
    /// <inheritdoc />
    public override string ToString() => "LinearTeamsBody(hidden)";
}
