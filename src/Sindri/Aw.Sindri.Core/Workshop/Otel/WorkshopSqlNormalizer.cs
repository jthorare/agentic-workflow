namespace Aw.Sindri.Core.Workshop.Otel;

/// <summary>
/// Pre-ring SQL literal normalizer: replaces single-quoted string literals, dollar-quoted strings,
/// numeric literals, hex literals, and UUID literals with '?' before any span enters the ring buffer.
/// </summary>
public static class WorkshopSqlNormalizer
{
    /// <summary>Normalizes all literal values in <paramref name="sql"/> to '?'.</summary>
    /// <param name="sql">The raw SQL query text.</param>
    /// <returns>The literal-scrubbed SQL text, or empty string when <paramref name="sql"/> is blank.</returns>
    public static string Normalize(string? sql) =>
        throw new NotSupportedException("red: WorkshopSqlNormalizer.Normalize not yet implemented");
}
