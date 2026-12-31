using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Connections.Http;

/// <summary>The body of PUT /sindri/connections/{name}/key: the new key itself (the CLI reads its variable and sends the value), or the name of a variable in serve's environment (an agent).</summary>
/// <param name="Key">The new key. Secret: never echoed, logged or stored in a row.</param>
/// <param name="KeyEnv">The name of the environment variable in serve's environment that holds the new key, used when 'Key' is null.</param>
public sealed record ReplaceConnectionKeyBody(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Key = null,
    string? KeyEnv = null)
{
    /// <inheritdoc />
    public override string ToString() => "ReplaceConnectionKeyBody(hidden)";
}
