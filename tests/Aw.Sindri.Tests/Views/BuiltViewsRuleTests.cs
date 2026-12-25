using Aw.Kernel.Testing;

namespace Aw.Sindri.Tests.Views;

/// <summary>Every test source that starts the product host waits for its views, so no test class can send its first request into a rebuild (#6500).</summary>
[Lane(TestLane.Unit)]
public sealed class BuiltViewsRuleTests
{
    // why: each of these starts a host to look at the start itself, at a refusal or at a read, and sends no command that reads the views
    private static readonly string[] _noCommandThatReadsViews =
    [
        "Commands/CliStatusJsonTests.cs",
        "ListCommands/ListCommandsRouteTests.cs",
        "LoopbackBindingTests.cs",
        "Scheduling/ListedNextSlotTests.cs",
        "Server/ApiProblemTests.cs",
        "Server/ErrorExtensionsProblemTests.cs",
        "Server/ServePortTests.cs",
        "Views/FlakyServiceTests.cs",
    ];

    [Fact]
    public void Every_file_that_starts_the_product_host_waits_for_its_views()
    {
        var project = Path.Combine(RepoRoot(), "tests", "Aw.Sindri.Tests");
        var sep = Path.DirectorySeparatorChar;
        var forgot = Directory.EnumerateFiles(project, "*.cs", SearchOption.AllDirectories)
            .Select(file => (Name: Path.GetRelativePath(project, file).Replace(sep, '/'), Text: File.ReadAllText(file)))
            .Where(static f => !f.Name.StartsWith("bin/", StringComparison.Ordinal) && !f.Name.StartsWith("obj/", StringComparison.Ordinal))
            .Where(static f => StartsTheProductHost(f.Text) && !Waits(f.Text))
            .Select(static f => f.Name)
            .Except(_noCommandThatReadsViews, StringComparer.Ordinal)
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(forgot.Count == 0, "These files start the product host and don't call BuiltViews.Wait: " + string.Join(", ", forgot));
    }

    private static bool StartsTheProductHost(string text) =>
        text.Contains("LoopbackBinding.Build(", StringComparison.Ordinal) && text.Contains(".StartAsync(", StringComparison.Ordinal)
        && text.Contains("\"AW_SINDRI_HOME\"", StringComparison.Ordinal);

    // why: FirstPass is the other right way, for a host that runs no projector loop (the goldens)
    private static bool Waits(string text) =>
        text.Contains("BuiltViews.Wait(", StringComparison.Ordinal) || text.Contains("FirstPass.Publish(", StringComparison.Ordinal);

    private static string RepoRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
        {
            if (File.Exists(Path.Combine(directory.FullName, "AgenticWorkflow.slnx")))
            {
                return directory.FullName;
            }
        }

        throw new InvalidOperationException("AgenticWorkflow.slnx not found above the test assembly");
    }
}
