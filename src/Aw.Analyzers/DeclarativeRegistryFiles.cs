namespace Aw.Analyzers;

/// <summary>
/// Audited declarative registry file patterns exempt from AW1005 (300-line file limit) and enforced at compile time
/// by AW1011 (160-character line limit). Imperative logic files remain under AW1005.
/// </summary>
internal static class DeclarativeRegistryFiles
{
    private static readonly string[] _containsPatterns =
    [
        "JsonContext",
        "ServiceCollectionExtensions",
    ];

    private static readonly string[] _suffixPatterns =
    [
        "Errors.cs",
        "Labels.cs",
        "Catalog.cs",
        "CommandTable.cs",
    ];

    private static readonly string[] _exactNames =
    [
        "Usage.cs",
        "SandboxCopy.cs",
        "RecordSql.cs",
    ];

    internal static bool IsMatch(string? filePath)
    {
        if (string.IsNullOrEmpty(filePath))
        {
            return false;
        }

        var name = FileNameOf(filePath!); // why: guarded by string.IsNullOrEmpty above
        if (!name.EndsWith(".cs", StringComparison.Ordinal))
        {
            return false;
        }

        return MatchesExact(name) || MatchesSuffix(name) || MatchesContains(name);
    }

    private static string FileNameOf(string filePath)
    {
        var slash = filePath.LastIndexOf('/');
        var backslash = filePath.LastIndexOf('\\');
        var separator = slash > backslash ? slash : backslash;
        return separator >= 0 ? filePath.Substring(separator + 1) : filePath;
    }

    private static bool MatchesExact(string name)
    {
        foreach (var exact in _exactNames)
        {
            if (string.Equals(name, exact, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesSuffix(string name)
    {
        foreach (var suffix in _suffixPatterns)
        {
            if (name.EndsWith(suffix, StringComparison.Ordinal))
            {
                return true;
            }
        }

        return false;
    }

    private static bool MatchesContains(string name)
    {
        foreach (var token in _containsPatterns)
        {
            if (name.IndexOf(token, StringComparison.Ordinal) >= 0)
            {
                return true;
            }
        }

        return false;
    }
}
