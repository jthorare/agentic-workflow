using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop;
using Aw.Sindri.Infrastructure.Workshop;
using Aw.Sindri.Tests.Ledger;

namespace Aw.Sindri.Tests.Workshop;

/// <summary>Issue 7047: what a workshop file may say, and which change of it gives another hash.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopFileTests
{
    private const string Api = """{ "name": "api", "kind": "server", "run": ["serve", "{port}"], "ready": "/health" }""";

    [Fact]
    public async Task The_only_server_is_the_one_that_opens()
    {
        var plan = (await Read($$"""{ "version": 1, "steps": [ { "name": "install", "kind": "command", "run": ["npm", "ci"], "dir": "web" }, {{Api}} ] }""")).Value;

        Assert.Equal([WorkshopStepKind.Command, WorkshopStepKind.Server], plan.Steps.Select(static s => s.Kind));
        Assert.Equal([false, true], plan.Steps.Select(static s => s.Open));
    }

    [Theory]
    [InlineData("""{ "name": "api", "kind": "server", "run": ["serve"], "ready": "/", "env": { "A": "b" } }""")]
    [InlineData("""{ "name": "api", "kind": "server", "run": ["serve"] }""")]
    [InlineData("""{ "name": "api", "kind": "server", "run": ["serve"], "ready": "//example.com/" }""")]
    [InlineData("""{ "name": "api", "kind": "server", "run": [], "ready": "/" }""")]
    [InlineData("""{ "name": "api", "kind": "server", "run": [null], "ready": "/" }""")]
    [InlineData("""{ "name": "api", "kind": "server", "run": ["serve \u202e"], "ready": "/" }""")]
    [InlineData("""{ "name": "API 1", "kind": "server", "run": ["serve"], "ready": "/" }""")]
    [InlineData("""{ "name": "api", "kind": "server", "run": ["serve"], "ready": "/", "dir": "../else" }""")]
    [InlineData("""{ "name": "api", "kind": "server", "run": ["serve"], "ready": "/", "settings": "/etc/passwd" }""")]
    [InlineData("""{ "name": "api", "kind": "server", "run": ["serve", "{port:web}"], "ready": "/" }""")]
    [InlineData("""{ "name": "api", "kind": "command", "run": ["build"] }""")]
    [InlineData("""{ "name": "one", "kind": "command", "run": ["build", "{port}"] },""" + Api)]
    [InlineData(Api + "," + Api)]
    [InlineData(Api + """, { "name": "web", "kind": "server", "run": ["serve"], "ready": "/" }""")]
    [InlineData("")]
    public async Task A_file_that_breaks_a_rule_is_refused(string steps) =>
        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, (await Read($$"""{ "version": 1, "steps": [ {{steps}} ] }""")).Error.Code);

    [Fact]
    public async Task Another_version_is_refused() =>
        Assert.Equal(SindriErrors.WorkshopFileInvalid.Code, (await Read($$"""{ "version": 2, "steps": [ {{Api}} ] }""")).Error.Code);

    [Fact]
    public void Every_field_of_a_step_changes_the_hash()
    {
        var step = new WorkshopStep("api", WorkshopStepKind.Server, ["serve", "a b"], "web", "/health", ".env", Open: true);
        WorkshopStep[] changed =
        [
            step with { Name = "app" },
            step with { Run = ["serve", "a", "b"] },
            step with { Run = ["serve", "a c"] },
            step with { Dir = null },
            step with { Ready = "/" },
            step with { Settings = ".env.local" },
        ];

        var hashes = changed.Prepend(step).Select(static s => WorkshopPlan.Create([s]).Value.Hash).ToList();

        Assert.Equal(hashes.Count, hashes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public async Task The_layout_of_the_file_does_not_change_the_hash() =>
        Assert.Equal(
            (await Read($$"""{ "version": 1, "steps": [ {{Api}} ] }""")).Value.Hash,
            (await Read("""{"$schema":"x","steps":[{"ready":"/health","run":["serve","{port}"],"open":true,"kind":"server","name":"api"}],"version":1}""")).Value.Hash);

    private static async Task<Aw.Kernel.Result<WorkshopPlan>> Read(string text)
    {
        using var home = new TempHome();
        WorkshopRig.Write(home.Path, text);
        return await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken);
    }
}
