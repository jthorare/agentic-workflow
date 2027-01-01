using Aw.Kernel;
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
            step with { Kind = WorkshopStepKind.Command },
            step with { Open = false },
            step with { Run = ["serve", "a", "b"] },
            step with { Run = ["serve", "a c"] },
            step with { Dir = null },
            step with { Ready = "/" },
            step with { Settings = ".env.local" },
        ];

        var hashes = changed.Prepend(step).Select(static s => WorkshopPlan.HashOf([s], [])).ToList();

        Assert.Equal(hashes.Count, hashes.Distinct(StringComparer.Ordinal).Count());
    }

    [Fact]
    public void Another_page_that_opens_changes_the_hash()
    {
        var api = new WorkshopStep("api", WorkshopStepKind.Server, ["serve"], Ready: "/");
        var web = api with { Name = "web" };

        Assert.NotEqual(WorkshopPlan.Create([api with { Open = true }, web]).Value.Hash, WorkshopPlan.Create([api, web with { Open = true }]).Value.Hash, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData(20, 1, 1, true)]
    [InlineData(21, 1, 1, false)]
    [InlineData(1, 100, 1, true)]
    [InlineData(1, 101, 1, false)]
    [InlineData(1, 1, 4000, true)]
    [InlineData(1, 1, 4001, false)]
    public void Steps_words_and_letters_have_a_limit(int steps, int words, int letters, bool fits)
    {
        var word = new string('a', letters);
        var plan = WorkshopPlan.Create([.. Enumerable.Range(1, steps).Select(at => new WorkshopStep(string.Create(System.Globalization.CultureInfo.InvariantCulture, $"s{at}"), WorkshopStepKind.Server, [.. Enumerable.Repeat(word, words)], Ready: "/", Open: at == 1))]);

        Assert.Equal(fits, !plan.IsError);
    }

    [Theory]
    [InlineData(64 * 1024, true)]
    [InlineData((64 * 1024) + 1, false)]
    public async Task The_file_has_a_limit_of_64_KB(int bytes, bool fits)
    {
        var file = $$"""{ "version": 1, "steps": [ {{Api}} ] }""";

        Assert.Equal(fits, !(await Read(file.PadRight(bytes))).IsError);
    }

    [Theory]
    [InlineData(0x00A0)]
    [InlineData(0x034F)]
    [InlineData(0x115F)]
    [InlineData(0x2003)]
    [InlineData(0x2800)]
    [InlineData(0x3164)]
    [InlineData(0xFE0F)]
    [InlineData(0xFFA0)]
    public void A_character_that_is_not_seen_is_refused(int letter)
    {
        var word = "a" + char.ConvertFromUtf32(letter);
        var step = new WorkshopStep("api", WorkshopStepKind.Server, ["serve"], Ready: "/");

        Assert.True(WorkshopPlan.Create([step with { Run = ["serve", word] }]).IsError);
        Assert.True(WorkshopPlan.Create([step with { Dir = word }]).IsError);
        Assert.True(WorkshopPlan.Create([step with { Settings = word }]).IsError);
    }

    [Fact]
    public async Task The_layout_of_the_file_does_not_change_the_hash() =>
        Assert.Equal(
            (await Read($$"""{ "version": 1, "steps": [ {{Api}} ] }""")).Value.Hash,
            (await Read("""{"$schema":"x","steps":[{"ready":"/health","run":["serve","{port}"],"open":true,"kind":"server","name":"api"}],"version":1}""")).Value.Hash);

    private static async Task<Result<WorkshopPlan>> Read(string text)
    {
        using var home = new TempHome();
        WorkshopRig.Write(home.Path, text);
        return await new FileWorkshopFiles().Read(home.Path, TestContext.Current.CancellationToken);
    }
}
