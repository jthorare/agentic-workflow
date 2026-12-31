namespace Aw.Sindri.Contracts.Sessions;

/// <summary>Which session a call is about.</summary>
/// <param name="Provider">The agent.</param>
/// <param name="Id">The session's id.</param>
public sealed record SessionKey(string Provider, string Id)
{
    /// <inheritdoc />
    public override string ToString() => "SessionKey(hidden)";
}
