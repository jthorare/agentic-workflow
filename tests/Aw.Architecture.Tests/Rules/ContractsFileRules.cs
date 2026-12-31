using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Aw.Architecture.Tests.Rules;

/// <summary>
/// ARCH-CONTRACTS-001: every Features/**/*Contracts.cs (and *.Features/**/*Contracts.cs) file declares only
/// record, record struct, or enum DTO types — zero classes, services, handlers, interfaces, delegates, or non-record structs.
/// </summary>
public static class ContractsFileRules
{
    /// <summary>Rule id.</summary>
    public const string Id = "ARCH-CONTRACTS-001";

    private const string Fix =
        "keep only record, record struct, or enum DTO declarations in *Contracts.cs; move classes, services, handlers, interfaces, delegates, or non-record structs into their own files";

    private static readonly CSharpParseOptions _parseOptions = new(LanguageVersion.Latest);

    /// <summary>Whether a repo-relative path is a Features *Contracts.cs file subject to ARCH-CONTRACTS-001.</summary>
    /// <param name="relativePath">Repo-relative path using forward or back slashes.</param>
    /// <returns>True when the path lives under a Features folder or *.Features project and ends with Contracts.cs.</returns>
    public static bool IsContractsFile(string relativePath)
    {
        var norm = relativePath.Replace('\\', '/');
        if (!norm.EndsWith("Contracts.cs", StringComparison.Ordinal)
            || norm.Contains("/bin/", StringComparison.Ordinal)
            || norm.Contains("/obj/", StringComparison.Ordinal))
        {
            return false;
        }

        var segments = norm.Split('/');
        return segments[..^1].Any(IsFeaturesSegment);
    }

    /// <summary>Checks every matching *Contracts.cs file under <paramref name="srcRoot"/>.</summary>
    /// <param name="srcRoot">Absolute path to the repository's src/ directory.</param>
    /// <returns>Violations found across all matching *Contracts.cs files.</returns>
    public static IReadOnlyList<Violation> CheckDirectory(string srcRoot)
    {
        if (!Directory.Exists(srcRoot))
        {
            throw new DirectoryNotFoundException($"Source directory not found: {srcRoot}");
        }

        return [.. Directory.EnumerateFiles(srcRoot, "*Contracts.cs", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => (File: file, Rel: "src/" + Path.GetRelativePath(srcRoot, file).Replace('\\', '/')))
            .Where(item => IsContractsFile(item.Rel))
            .SelectMany(item => CheckSource(item.Rel, File.ReadAllText(item.File)))];
    }

    /// <summary>Checks one *Contracts.cs file's C# source text using Roslyn's syntax parser.</summary>
    /// <param name="path">File path used in diagnostic messages.</param>
    /// <param name="source">C# source text.</param>
    /// <returns>Violations for any non-record/non-enum type declaration.</returns>
    public static IReadOnlyList<Violation> CheckSource(string path, string source)
    {
        var ct = TestContext.Current?.CancellationToken ?? CancellationToken.None;
        var root = CSharpSyntaxTree.ParseText(source, _parseOptions, path, cancellationToken: ct).GetRoot(ct);
        List<Violation> violations = [];
        CheckRoot(root, path, violations, ct);
        return violations;
    }

    private static void CheckRoot(SyntaxNode root, string path, List<Violation> violations, CancellationToken ct)
    {
        foreach (var node in root.DescendantNodes())
        {
            if (TryDescribeForbidden(node, out var kind, out var name))
            {
                violations.Add(new Violation(
                    Id,
                    $"{path} declares '{kind} {name}'; *Contracts.cs files may declare only record, record struct, or enum DTOs",
                    Fix));
            }
        }

        // Also scan inactive #if/#elif/#else branches (DisabledTextTrivia) so preprocessor directives cannot hide non-DTO types.
        foreach (var trivia in root.DescendantTrivia())
        {
            if (!trivia.IsKind(SyntaxKind.DisabledTextTrivia))
            {
                continue;
            }

            var disabledRoot = CSharpSyntaxTree.ParseText(trivia.ToFullString(), _parseOptions, path, cancellationToken: ct).GetRoot(ct);
            CheckRoot(disabledRoot, path, violations, ct);
        }
    }

    private static bool IsFeaturesSegment(string segment) =>
        string.Equals(segment, "Features", StringComparison.Ordinal)
        || segment.EndsWith(".Features", StringComparison.Ordinal);

    private static bool TryDescribeForbidden(SyntaxNode node, out string kind, out string name)
    {
        switch (node)
        {
            case ClassDeclarationSyntax c:
                kind = "class";
                name = c.Identifier.Text;
                return true;
            case StructDeclarationSyntax s:
                kind = "struct";
                name = s.Identifier.Text;
                return true;
            case InterfaceDeclarationSyntax iface:
                kind = "interface";
                name = iface.Identifier.Text;
                return true;
            case DelegateDeclarationSyntax del:
                kind = "delegate";
                name = del.Identifier.Text;
                return true;
            default:
                kind = string.Empty;
                name = string.Empty;
                return false;
        }
    }
}
