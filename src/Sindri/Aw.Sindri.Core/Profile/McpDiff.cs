namespace Aw.Sindri.Core.Profile;

/// <summary>The 'mcp:' key paths a profile sets, for the profile diff to compare. An absent key has no path, so adding one shows as a change.</summary>
internal static class McpDiff
{
    internal static IEnumerable<(string Key, string Value)> Keys(McpProfileSettings? mcp) =>
        mcp is null ? [] : [("mcp.surface", mcp.Surface ?? "(default)")];   // a bare "mcp: {}" changes the hash, so it shows too
}
