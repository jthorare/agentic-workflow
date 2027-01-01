namespace Aw.Hooks.Core.Model;

/// <summary>Canonical wire names and parsing for <see cref="ProviderKind"/>.</summary>
public static class ProviderKindNames
{
    /// <summary>Returns the lowercase wire name for <paramref name="provider"/>.</summary>
    /// <param name="provider">The provider.</param>
    /// <returns>The wire name ('claude', 'codex', 'cursor', or 'antigravity').</returns>
    public static string ToWireName(ProviderKind provider) => provider switch
    {
        ProviderKind.Claude => "claude",
        ProviderKind.Codex => "codex",
        ProviderKind.Cursor => "cursor",
        ProviderKind.Antigravity => "antigravity",
        _ => "claude",
    };

    /// <summary>Tries to parse a provider name (case-insensitive).</summary>
    /// <param name="text">The provider text.</param>
    /// <param name="provider">The parsed provider.</param>
    /// <returns>True when recognized.</returns>
    public static bool TryParse(string? text, out ProviderKind provider)
    {
        switch (text?.Trim().ToLowerInvariant())
        {
            case "claude":
            case "claude-code":
                provider = ProviderKind.Claude;
                return true;
            case "codex":
                provider = ProviderKind.Codex;
                return true;
            case "cursor":
                provider = ProviderKind.Cursor;
                return true;
            case "antigravity":
            case "agy":
                provider = ProviderKind.Antigravity;
                return true;
            default:
                provider = default;
                return false;
        }
    }
}
