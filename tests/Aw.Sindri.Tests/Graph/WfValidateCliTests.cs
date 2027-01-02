using Aw.Sindri.Client;
using System.Text.Json;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Validation;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.Ledger;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Graph;

/// <summary>'sindri wf validate' in process against graph files on disk: exit 0 pass, 1 findings, 2 usage; it writes nothing under the home.</summary>
public sealed class WfValidateCliTests : IDisposable
{
    private const string TwoTriggers = """{ "version": 1, "name": "Two triggers", "nodes": [ { "id": "daily", "type": "schedule", "config": { "cron": "0 7 * * 1-5" } }, { "id": "hourly", "type": "schedule", "config": { "cron": "0 * * * *" } }, { "id": "tell", "type": "notify", "config": { "title": "Hi" } } ], "edges": [ { "from": "daily", "to": "tell" }, { "from": "hourly", "to": "tell" } ] }""";

    private const string Fine = """{ "version": 1, "name": "Fine", "nodes": [ { "id": "daily", "type": "schedule", "config": { "cron": "0 7 * * 1-5" } }, { "id": "tell", "type": "notify", "config": { "title": "Hi" } } ], "edges": [ { "from": "daily", "to": "tell" } ] }""";

    private readonly TempHome _work = new();
    private readonly TempHome _home = new();

    public void Dispose()
    {
        _work.Dispose();
        _home.Dispose();
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_graph_with_two_triggers_prints_the_finding_and_exits_1()
    {
        var run = await Run(Put("two.json", TwoTriggers));

        Assert.Equal(1, run.Exit);
        Assert.Contains("GRAPH-TRIGGER-001 node 'daily', 'hourly'", run.Stdout, StringComparison.Ordinal);
        Assert.Equal(string.Empty, run.Stderr);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_graph_that_passes_exits_0_and_json_carries_the_hash_and_no_findings()
    {
        var file = Put("fine.json", Fine);

        var text = await Run(file);
        var json = await Run(file, "--json");

        Assert.Equal(0, text.Exit);
        using var document = JsonDocument.Parse(json.Stdout);
        Assert.Equal(0, json.Exit);
        Assert.True(document.RootElement.GetProperty("passed").GetBoolean());
        Assert.StartsWith("sha256:", document.RootElement.GetProperty("hash").GetString(), StringComparison.Ordinal);
        Assert.Equal(0, document.RootElement.GetProperty("findings").GetArrayLength());
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_missing_file_or_no_file_is_a_usage_error_with_exit_2()
    {
        var none = await Run();
        var missing = await Run(Path.Combine(_work.Path, "missing.json"));

        Assert.Equal(2, none.Exit);
        Assert.Equal(2, missing.Exit);
        Assert.Contains("SND-CLI-003", none.Stderr + missing.Stderr, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "integration")]
    [InlineData("""{ "version": 1, "name": "x", "nodes": [ null ] }""", "nodes[0]")]
    [InlineData("""{ "version": 1, "name": "x", "nodes": [ { "id": "daily", "type": "schedule", "config": { "cron": "0 7 * * *" } } ], "edges": [ null ] }""", "edges[0]")]
    [InlineData("""{ "version": 1, "name": "x", "nodes": [ { "id": "daily", "type": "schedule", "config": { "cron": "0 7 * * *" } }, { "id": "tell", "config": { } } ] }""", "nodes[1].type")]
    [InlineData("""{ "version": 1, "name": "x", "nodes": [ { "id": "tell", "type": "notify" } ] }""", "nodes[0].config")]
    [InlineData("""{ "version": 1, "name": "x", "nodes": [ { "type": "notify", "config": { "title": "Hi" } } ] }""", "nodes[0].id")]
    [InlineData("""{ "version": 1, "name": "x", "nodes": [ { "id": "tell", "type": "notify", "config": { "title": "Hi" } } ], "edges": [ { "to": "tell" } ] }""", "edges[0].from")]
    [InlineData("""{ "version": 1, "name": "x", "nodes": [ { "id": "tell", "type": "notify", "config": { "title": "Hi" } } ], "edges": [ { "from": "tell" } ] }""", "edges[0].to")]
    public async Task A_malformed_document_exits_1_with_SND_GRAPH_001_naming_the_path(string document, string path)
    {
        var run = await Run(Put("bad.json", document));

        Assert.Equal(1, run.Exit);
        Assert.Contains("SND-GRAPH-001", run.Stdout, StringComparison.Ordinal);
        Assert.Contains(path, run.Stdout, StringComparison.Ordinal);
        Assert.Equal(string.Empty, run.Stderr);
    }

    [Fact, Trait("Lane", "integration")]
    public async Task A_run_skill_node_is_checked_against_the_skills_folder_the_composition_reads()
    {
        var good = Put("good.json", RunSkill("review", """{"pr":"42"}"""));
        var camel = Put("camel.json", RunSkill("officeHours", """{"idea":"x"}"""));

        var passed = await Run([good], SkillFixtures.Folder);
        var refused = await Run([camel], SkillFixtures.Folder);
        var noFolder = await Run([good], Path.Combine(_work.Path, "no-skills"));

        Assert.Equal(0, passed.Exit);
        Assert.Equal(1, refused.Exit);
        Assert.Contains("'office-hours'", refused.Stdout, StringComparison.Ordinal);
        Assert.Equal(1, noFolder.Exit);
        Assert.Contains("no skill block is loaded", noFolder.Stdout, StringComparison.Ordinal);
    }

    private static string RunSkill(string skill, string inputs) =>
        $$"""{ "version": 1, "name": "Skill", "nodes": [ { "id": "daily", "type": "schedule", "config": { "cron": "0 7 * * 1-5" } }, { "id": "check", "type": "run_skill", "config": { "skill": "{{skill}}", "repo": "web", "inputs": {{inputs}}, "timeout": "2h" } } ], "edges": [ { "from": "daily", "to": "check" } ] }""";

    private string Put(string name, string text)
    {
        var path = Path.Combine(_work.Path, name);
        File.WriteAllText(path, text);
        return path;
    }

    private Task<CliRun> Run(params string[] args) => Run(args, skills: null);

    // why: the folder reaches the composition as AW_SINDRI_SKILLS_DIR, as SkillsFlag hands it on for '--skills'; the run_skill block reads the ISkillBlocks the composition loaded from it
    private async Task<CliRun> Run(string[] args, string? skills)
    {
        var collection = Composition.Compose(new ServiceCollection(), name => name switch { "AW_SINDRI_HOME" => _home.Path, "AW_SINDRI_SKILLS_DIR" => skills ?? Path.Combine(_work.Path, "none"), _ => null }, new FakeTimeProvider());
        _ = collection.AddSingleton<IGraphBlockCatalog>(static sp => new TestCatalog(sp.GetRequiredService<ISkillBlocks>()));
        _ = collection.AddSingleton<IGraphWorld>(new AnyWorld());
        var provider = collection.BuildServiceProvider();
        await using var disposeProvider = provider;
        await using var scope = provider.CreateAsyncScope();
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var output = new Output(stdout, stderr, scope.ServiceProvider.GetRequiredService<JsonSerializerOptions>());

        var exit = await WfValidateCommand.Run(args, scope.ServiceProvider, output, TestContext.Current.CancellationToken);

        Assert.Empty(Directory.EnumerateFileSystemEntries(_home.Path));
        return new CliRun(exit, stdout.ToString(), stderr.ToString());
    }

    private sealed class TestCatalog(ISkillBlocks skills) : IGraphBlockCatalog
    {
        public IReadOnlyDictionary<string, IGraphBlockType> Types { get; } = new Dictionary<string, IGraphBlockType>(GraphFixtures.Blocks, StringComparer.Ordinal) { ["run_skill"] = new RunSkillBlock(skills) };
    }

    private sealed class AnyWorld : IGraphWorld
    {
        public GraphLookup Repo(string name) => GraphLookup.Known;

        public GraphLookup Connection(string name) => GraphLookup.Known;

        public GraphLookup Memory(string name) => GraphLookup.Known;
    }

    private sealed record CliRun(int Exit, string Stdout, string Stderr);
}
