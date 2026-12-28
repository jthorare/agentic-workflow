using System.Globalization;

namespace Aw.Sindri.Core.Sessions;

/// <summary>What the command line and the MCP tools say after the word 'idle' of an agent whose own background work runs.</summary>
public static class OwnWorkWords
{
    /// <summary>The words, with the separator in front.</summary>
    /// <param name="since">Since when the work runs; null when none runs.</param>
    /// <returns>The words, or an empty text.</returns>
    public static string After(DateTimeOffset? since) =>
        since is { } at ? " · work runs in the background since " + at.UtcDateTime.ToString("yyyy-MM-ddTHH:mm:ss'Z'", CultureInfo.InvariantCulture) : string.Empty;
}
