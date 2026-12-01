using System.Text.RegularExpressions;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// A view-model member that only tests reach is dead weight in the product (#4831). Read from the source text: members declared
/// public or internal in the Sindri UI's ViewModels namespaces that no other line under src/ (C# or axaml) names, while a test does.
/// A name counts as reached when it appears in a non-comment src line more often than view-model files declare it, so a use in
/// another C# file, a binding path in axaml, a nameof and a use inside the declaring file all count.
/// </summary>
public static partial class TestOnlyViewModelMemberRules
{
    /// <summary>A view-model member is reached only by tests and is not on the allow-list.</summary>
    public const string Id = "ARCH-VMTESTONLY-001";

    private const string UiProject = "src/Sindri/Aw.Sindri.Ui/";

    [GeneratedRegex(@"^\s*(?:public|internal)\s+(?<rest>.+)$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Declaration { get; }

    [GeneratedRegex(@"\b(?:class|record|struct|interface)\s+(?<name>\w+)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex TypeDeclaration { get; }

    [GeneratedRegex(@"^(?:(?:static|virtual|sealed|new|required|readonly|abstract|async|partial|unsafe|volatile|extern)\s+)+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Modifiers { get; }

    [GeneratedRegex(@"(?<name>\w+)\s*(?:<[^<>()]*>)?\s*(?<end>\(|\{|=>|=|;)", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex MemberName { get; }

    [GeneratedRegex(@"\bnamespace\s+[\w.]*ViewModels\b", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex ViewModelNamespace { get; }

    [GeneratedRegex(@"\w+", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Word { get; }

    /// <summary>Finds the members only tests reach.</summary>
    /// <param name="src">Each production file (C# and axaml) under src/: repo-relative path and text.</param>
    /// <param name="tests">Each C# file under tests/: repo-relative path and text.</param>
    /// <returns>One Type.Member per offender, sorted.</returns>
    public static IReadOnlyList<string> Find(IReadOnlyList<(string Path, string Text)> src, IReadOnlyList<(string Path, string Text)> tests)
    {
        ArgumentNullException.ThrowIfNull(src);
        ArgumentNullException.ThrowIfNull(tests);
        var declared = src.Where(IsViewModelFile).SelectMany(f => Declared(f.Text)).ToList();
        if (declared.Count == 0)
        {
            return [];
        }

        var srcWords = WordCounts(src.Select(f => f.Text));
        var testWords = WordCounts(tests.Select(f => f.Text));
        var declarations = declared.GroupBy(d => d.Member, StringComparer.Ordinal).ToDictionary(g => g.Key, g => g.Count(), StringComparer.Ordinal);
        return [.. declared
            .Where(d => srcWords.GetValueOrDefault(d.Member) <= declarations[d.Member] && testWords.GetValueOrDefault(d.Member) > 0)
            .Select(d => $"{d.Type}.{d.Member}")
            .Distinct(StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)];
    }

    private static bool IsViewModelFile((string Path, string Text) file) =>
        file.Path.EndsWith(".cs", StringComparison.Ordinal) && file.Path.StartsWith(UiProject, StringComparison.Ordinal)
        && (file.Path.Contains("/ViewModels/", StringComparison.Ordinal) || ViewModelNamespace.IsMatch(file.Text));

    private static Dictionary<string, int> WordCounts(IEnumerable<string> texts)
    {
        var counts = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var text in texts)
        {
            foreach (var line in text.Split('\n'))
            {
                if (line.AsSpan().TrimStart().StartsWith("//", StringComparison.Ordinal))
                {
                    continue;
                }

                foreach (var word in Word.Matches(line))
                {
                    var key = ((Match)word).Value;
                    counts[key] = counts.GetValueOrDefault(key) + 1;
                }
            }
        }

        return counts;
    }

    private static IEnumerable<(string Type, string Member)> Declared(string text)
    {
        var type = string.Empty;
        foreach (var line in text.Split('\n'))
        {
            var typeMatch = TypeDeclaration.Match(line);
            var declaration = Declaration.Match(line);
            if (typeMatch.Success && !line.AsSpan().TrimStart().StartsWith("//", StringComparison.Ordinal))
            {
                type = typeMatch.Groups["name"].Value;
            }

            if (declaration.Success && !typeMatch.Success && type.Length > 0 && MemberOf(declaration.Groups["rest"].Value) is { } member)
            {
                yield return (type, member);
            }
        }
    }

    // why: null for what is not a plain member: an override or event, a constructor (the name opens the text), an operator, a delegate or an enum.
    private static string? MemberOf(string afterAccess)
    {
        var rest = afterAccess;
        if (rest.StartsWith("override ", StringComparison.Ordinal) || rest.Contains(" override ", StringComparison.Ordinal)
            || rest.StartsWith("event ", StringComparison.Ordinal) || rest.StartsWith("delegate ", StringComparison.Ordinal)
            || rest.StartsWith("enum ", StringComparison.Ordinal) || rest.Contains("operator", StringComparison.Ordinal))
        {
            return null;
        }

        rest = Modifiers.Replace(rest, string.Empty);
        var match = MemberName.Match(rest);
        return match.Success && match.Index > 0 ? match.Groups["name"].Value : null;
    }
}
