namespace Aw.Redaction;

/// <summary>Builds a SQL template for a saved record.</summary>
public static class SqlNormalizer
{
    /// <summary>Removes comments and replaces literals with question marks.</summary>
    /// <param name="sql">The SQL statement.</param>
    /// <returns>A single line of up to 512 characters.</returns>
    public static Cleaned Normalize(string sql) => throw new NotSupportedException();
}
