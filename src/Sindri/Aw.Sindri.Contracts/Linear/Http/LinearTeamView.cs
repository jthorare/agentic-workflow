namespace Aw.Sindri.Contracts.Linear.Http;

/// <summary>An issue's team.</summary>
/// <param name="Id">The team's Linear id.</param>
/// <param name="Key">The team's key, 'ENG'.</param>
public sealed record LinearTeamView(string Id, string Key)
{
    /// <inheritdoc />
    public override string ToString() => "LinearTeamView(hidden)";
}
