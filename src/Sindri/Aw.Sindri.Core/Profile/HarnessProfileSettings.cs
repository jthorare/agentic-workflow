using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The profile's top-level 'harness:' block: settings of the agent-harness runtime. Left out of the canonical JSON when absent, so a profile without it keeps its hash.
/// </summary>
/// <param name="Gateway">The tokenized gateway endpoint (/sindri/gateway/mcp).</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record HarnessProfileSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] GatewayProfileSettings? Gateway = null)
{
    /// <summary>Whether <paramref name="settings"/> turns the gateway endpoint on; an absent block or key is off.</summary>
    /// <param name="settings">The profile's block, or null.</param>
    /// <returns>True only when 'harness.gateway.enabled' is true.</returns>
    public static bool GatewayEnabled(HarnessProfileSettings? settings) => settings?.Gateway?.Enabled == true;
}
