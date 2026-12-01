using System.Text.RegularExpressions;

namespace Aw.Context.Core.Extract.Imports;

/// <summary>
/// The imports of the repo's TS and JS files that resolve to another file of the repo: the file each specifier names, and, for each name the file imports
/// (named or default), the file that declares it when a barrel stands between them, so a user of a service imported through 'export * as Ns' or 'export *'
/// also depends on the service's own file. A namespace import ('import * as Ns from' a barrel) does the same for each 'Ns.Member' the file writes.
/// </summary>
internal static partial class TsImports
{
    private static readonly string[] _sourceExtensions = [".ts", ".tsx", ".js", ".jsx", ".mjs"];

    internal static IReadOnlyList<ImportPair> Find(IReadOnlyList<SourceFile> files)
    {
        var resolver = new TsSymbolResolver(files);
        return [.. files.Where(IsSource).SelectMany(file => Imports(resolver, file))];
    }

    private static bool IsSource(SourceFile file) => _sourceExtensions.Any(e => file.Path.EndsWith(e, StringComparison.Ordinal));

    private static IEnumerable<ImportPair> Imports(TsSymbolResolver resolver, SourceFile file)
    {
        var bindings = TsImportBindings.Read(file.Text);
        var modules = TsSpecifiers.Read(file.Text).Select(s => resolver.Module(file.Path, s));
        var declaring = bindings.Where(b => b.Kind != ImportKind.Namespace).Select(b => resolver.Resolve(file.Path, b.Local)?.File);
        return modules.Concat(declaring).Concat(MemberFiles(resolver, file, bindings)).OfType<string>().Distinct(StringComparer.Ordinal).Select(to => new ImportPair(file.Path, to));
    }

    // 'import * as Ns from "x"' and 'Ns.Member' in the text: the file that declares Member, which is not x when x is a barrel
    private static IEnumerable<string?> MemberFiles(TsSymbolResolver resolver, SourceFile file, IReadOnlyList<ImportBinding> bindings)
    {
        var namespaces = bindings.Where(b => b.Kind == ImportKind.Namespace).Select(b => b.Local).ToHashSet(StringComparer.Ordinal);
        if (namespaces.Count == 0)
        {
            return [];
        }

        try
        {
            return [.. Access.Matches(Comments.Strip(file.Text))
                .Select(m => (Ns: m.Groups["n"].Value, Member: m.Groups["m"].Value))
                .Where(a => namespaces.Contains(a.Ns))
                .Distinct()
                .Select(a => resolver.Member(file.Path, a.Ns, a.Member)?.File)];
        }
        catch (RegexMatchTimeoutException)
        {
            return [];   // why: a file that defeats the pattern keeps the edges it already has
        }
    }

    [GeneratedRegex("(?<![\\w$.])(?<n>[A-Za-z_$][\\w$]*)\\.(?<m>[A-Za-z_$][\\w$]*)", RegexOptions.CultureInvariant | RegexOptions.ExplicitCapture, matchTimeoutMilliseconds: 1000)]
    private static partial Regex Access { get; }
}
