using Aw.Kernel;

namespace Aw.Sindri.Core.Profile;

/// <summary>The checks of the 'mcp:' block: the surface is one of the two this build knows.</summary>
internal static class McpRules
{
    internal static Error? Check(McpProfileSettings? mcp) =>
        mcp?.Surface is { } surface && surface is not (McpProfileSettings.Compact or McpProfileSettings.Full)
            ? SindriErrors.ProfileInvalid.With($"mcp.surface: '{surface}' is not a surface; use 'compact' (the eight core tools) or 'full' (every tool)")
            : null;
}
