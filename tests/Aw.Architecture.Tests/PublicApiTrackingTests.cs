using System.Xml.Linq;

namespace Aw.Architecture.Tests;

/// <summary>
/// Public API tracking is opt-in (Directory.Build.targets, AwTrackPublicApi): the listed projects, and no other, set the
/// property, keep PublicAPI.*.txt files and load the analyzer.
/// </summary>
[Trait("Lane", "integration")]
public sealed class PublicApiTrackingTests
{
    private const string Analyzer = "Microsoft.CodeAnalysis.PublicApiAnalyzers";

    // A new entry is a decision: code outside the package relies on its public surface, so a change to it must show in the diff.
    private static readonly string[] _tracked =
    [
        "src/Aw.Kernel",
        "src/Redaction/Aw.Redaction",
        "src/Scrub/Aw.Scrub",
        "src/Toolkit/Aw.Sindri.Toolkit",
        "src/UiDriver/Aw.UiDriver.Avalonia",
        "src/UiDriver/Aw.UiDriver.Core",
    ];

    [Fact]
    public void Only_the_listed_projects_opt_in() =>
        Assert.Equal(_tracked, Folders(static project => XDocument.Load(project).Descendants("AwTrackPublicApi").Any(static e => e.Value.Trim() == "true")), StringComparer.Ordinal);

    [Fact]
    public void Only_the_listed_projects_keep_public_api_files()
    {
        var folders = Files("PublicAPI.*.txt").Select(FolderOf).Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal);
        Assert.Equal(_tracked, folders, StringComparer.Ordinal);
        Assert.All(_tracked, static folder =>
        {
            Assert.True(File.Exists(Path.Combine(Solution.RepoRoot, folder, "PublicAPI.Shipped.txt")), folder);
            Assert.True(File.Exists(Path.Combine(Solution.RepoRoot, folder, "PublicAPI.Unshipped.txt")), folder);
        });
    }

    [Fact]
    public void Only_the_listed_projects_load_the_analyzer() =>
        Assert.Equal(_tracked, Folders(static project =>
            File.ReadAllText(Path.Combine(Path.GetDirectoryName(project)!, "packages.lock.json")).Contains(Analyzer, StringComparison.Ordinal)), StringComparer.Ordinal);

    private static IEnumerable<string> Folders(Func<string, bool> matches) =>
        Solution.ProjectPaths.Where(p => matches(Path.Combine(Solution.RepoRoot, p))).Select(FolderOf).Order(StringComparer.Ordinal);

    private static IEnumerable<string> Files(string pattern) =>
        Directory.EnumerateFiles(Path.Combine(Solution.RepoRoot, "src"), pattern, SearchOption.AllDirectories)
            .Select(static p => Path.GetRelativePath(Solution.RepoRoot, p).Replace('\\', '/'));

    private static string FolderOf(string path) => path[..path.LastIndexOf('/')];
}
