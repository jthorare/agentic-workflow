using Aw.Sindri.Client;
using System.Globalization;
using System.Text.Json;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// Validates every stock workflow template under `templates/workflows/stock/` (issue 5514): each file must pass `wf validate`
/// against the real `skills/` folder with no error finding. Add a file to the folder and it is checked with no change here.
/// </summary>
public sealed class StockWorkflowTemplatesValidationTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly string _root = FindRepoRoot();

    public void Dispose() => _home.Dispose();

    [Fact, Trait("Lane", "integration")]
    public async Task Every_stock_template_passes_wf_validate_with_skills_and_no_error_finding()
    {
        var dir = Path.Combine(_root, "templates", "workflows", "stock");
        var files = Directory.EnumerateFiles(dir, "*.yaml").Order(StringComparer.Ordinal).ToList();
        Assert.NotEmpty(files);

        foreach (var path in files)
        {
            var name = Path.GetFileName(path);
            var (exit, stdout, stderr) = await ValidateFile(path, Path.Combine(_root, "skills"));
            Assert.True(exit == 0, string.Create(CultureInfo.InvariantCulture, $"{name} failed wf validate (exit {exit}): stdout={stdout} stderr={stderr}"));
            Assert.Equal(string.Empty, stderr);
            using var doc = JsonDocument.Parse(stdout);
            Assert.True(doc.RootElement.GetProperty("passed").GetBoolean(), $"{name} did not pass: {stdout}");
            Assert.DoesNotContain(doc.RootElement.GetProperty("findings").EnumerateArray(), static f => string.Equals(f.GetProperty("severity").GetString(), "error", StringComparison.Ordinal));
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void The_stock_folder_holds_only_files_named_after_the_workflow_name_pattern()
    {
        var dir = Path.Combine(_root, "templates", "workflows", "stock");
        foreach (var path in Directory.EnumerateFiles(dir))
        {
            var name = Path.GetFileName(path);
            Assert.EndsWith("-v1.yaml", name, StringComparison.Ordinal);
        }
    }

    private async Task<(int Exit, string Stdout, string Stderr)> ValidateFile(string file, string skillsDir)
    {
        var collection = Composition.Compose(new ServiceCollection(), name => name switch
        {
            "AW_SINDRI_HOME" => _home.Path,
            "AW_SINDRI_SKILLS_DIR" => skillsDir,
            _ => null,
        }, new FakeTimeProvider());
        _ = collection.AddSingleton<IGraphWorld>(new KnownWorld());
        await using var provider = collection.BuildServiceProvider();
        await using var scope = provider.CreateAsyncScope();
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var output = new Output(stdout, stderr, scope.ServiceProvider.GetRequiredService<JsonSerializerOptions>());
        var exit = await WfValidateCommand.Run([file, "--json"], scope.ServiceProvider, output, TestContext.Current.CancellationToken);
        return (exit, stdout.ToString(), stderr.ToString());
    }

    private static string FindRepoRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            if (Directory.Exists(Path.Combine(dir.FullName, "templates", "workflows", "stock"))
                && Directory.Exists(Path.Combine(dir.FullName, "skills")))
            {
                return dir.FullName;
            }
        }

        throw new InvalidOperationException("Could not locate repository root containing templates/workflows/stock and skills");
    }

    private sealed class KnownWorld : IGraphWorld
    {
        public GraphLookup Repo(string name) => GraphLookup.Known;

        public GraphLookup Connection(string name) => GraphLookup.Known;

        public GraphLookup Memory(string name) => GraphLookup.Known;
    }
}
