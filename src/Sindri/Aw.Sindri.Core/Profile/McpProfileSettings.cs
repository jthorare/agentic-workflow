using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>
/// The profile's top-level 'mcp:' block (Executor MCP layer, PR 2): which tools Sindri's MCP endpoint lists. 'compact' lists the eight core tools and keeps every other tool callable by name;
/// 'full' lists them all. Left out of the canonical JSON when absent, so a profile without it keeps its hash.
/// </summary>
/// <param name="Surface">'compact' or 'full'; absent is <see cref="DefaultSurface"/>.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record McpProfileSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] string? Surface = null)
{
    /// <summary>The surface that lists the eight core tools.</summary>
    public const string Compact = "compact";

    /// <summary>The surface that lists every tool.</summary>
    public const string Full = "full";

    /// <summary>
    /// The surface a profile gets when it names none. Full keeps today's behavior: the long-tail tools stay listed until Executor (the lazy discovery layer) is installed
    /// and the owner sets 'compact'.
    /// </summary>
    public const string DefaultSurface = Full;

    /// <summary>Whether <paramref name="settings"/> asks for the compact surface; an absent block or key is <see cref="DefaultSurface"/>.</summary>
    /// <param name="settings">The profile's block, or null.</param>
    /// <returns>True when 'mcp.surface' is 'compact'.</returns>
    public static bool IsCompact(McpProfileSettings? settings) => string.Equals(settings?.Surface ?? DefaultSurface, Compact, StringComparison.Ordinal);
}
