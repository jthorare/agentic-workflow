namespace Aw.Sindri.Contracts.Connections;

/// <summary>DELETE /sindri/connections/{name}.</summary>
/// <param name="Name">The removed connection.</param>
/// <param name="SecretDeleted">Whether its stored secret was deleted too.</param>
public sealed record ConnectionRemoved(string Name, bool SecretDeleted)
{
    /// <inheritdoc />
    public override string ToString() => "ConnectionRemoved(hidden)";
}
