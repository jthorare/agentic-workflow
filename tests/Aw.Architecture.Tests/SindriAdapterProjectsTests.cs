namespace Aw.Architecture.Tests;

/// <summary>Sindri's adapters are four assemblies that share the Infrastructure layer (docs/csharp/sindri-projects.md). The layer rules read namespaces, so they can't see a reference between two of them.</summary>
[Trait("Lane", "integration")]
public sealed class SindriAdapterProjectsTests
{
    /// <summary>The most lines Aw.Sindri.Infrastructure may hold.</summary>
    private const int LineLimit = 45_000;

    [Theory]
    [InlineData("Aw.Sindri.Infrastructure", "")]
    [InlineData("Aw.Sindri.Sandbox", "")]
    [InlineData("Aw.Sindri.Workflows", "")]
    [InlineData("Aw.Sindri.Launch", "Aw.Sindri.Sandbox")]
    public void Only_Launch_references_another_adapter_project_and_only_the_sandbox(string project, string allowed)
    {
        string[] adapters = ["Aw.Sindri.Infrastructure", "Aw.Sindri.Launch", "Aw.Sindri.Sandbox", "Aw.Sindri.Workflows"];
        var assembly = Assert.Single(Production.Assemblies, a => string.Equals(a.GetName().Name, project, StringComparison.Ordinal));

        var references = assembly.GetReferencedAssemblies().Select(static a => a.Name).Intersect(adapters, StringComparer.Ordinal);

        Assert.Equal(allowed, string.Join(", ", references));
    }

    [Fact]
    public void Infrastructure_shrinks_below_45k_loc()
    {
        var folder = Path.Combine(Solution.RepoRoot, "src", "Sindri", "Aw.Sindri.Infrastructure");

        var lines = Directory.EnumerateFiles(folder, "*.cs", SearchOption.AllDirectories).Sum(static f => File.ReadLines(f).Count());

        Assert.True(lines > 0 && lines < LineLimit, $"Aw.Sindri.Infrastructure holds {lines} lines; the limit is {LineLimit}. Move a domain's adapters into a project of their own.");
    }
}
