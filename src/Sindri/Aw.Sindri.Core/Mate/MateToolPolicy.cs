namespace Aw.Sindri.Core.Mate;

/// <summary>
/// The MCP tool policy for the Centralized Mate on its dedicated <c lang="text">/sindri/mate/mcp</c> route:
/// full owner access across every Sindri MCP tool and running toolkit without needing a repo header.
/// </summary>
public static class MateToolPolicy
{
    private static readonly string[] _allowed = ["*"];

    /// <summary>The allowed tool patterns (<c lang="text">*</c>: full owner access).</summary>
    public static IReadOnlyCollection<string> Allowed => _allowed;

    /// <summary>Whether the Mate may list and call <paramref name="tool"/>: every non-whitespace tool name is allowed.</summary>
    /// <param name="tool">The tool's name.</param>
    /// <returns>True for any non-whitespace tool name.</returns>
    public static bool Allows(string tool) => !string.IsNullOrWhiteSpace(tool);
}
