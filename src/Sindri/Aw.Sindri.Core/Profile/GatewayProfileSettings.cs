using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The 'harness.gateway:' block: whether Sindri mints gateway tokens and serves /sindri/gateway/mcp. Off by default.</summary>
/// <param name="Enabled">True turns the endpoint and the token route on; absent is off.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record GatewayProfileSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] bool? Enabled = null);
