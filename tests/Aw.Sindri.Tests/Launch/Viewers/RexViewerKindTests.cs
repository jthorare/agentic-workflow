using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch.Viewers;

/// <summary>The 'rex' viewer kind in Sindri (#4698): Rex is aw-meta-launch's viewer, so Sindri reads the kind, opens nothing and prints the attach command, and says so.</summary>
[Lane(TestLane.Unit)]
public sealed class RexViewerKindTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-rex-").FullName;

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private static ITerminalViewer Rex(ViewerSection section) => LauncherServiceCollectionExtensions.Create(new FakeSessionHost(), TimeProvider.System, static _ => null, section);

    private static ViewerRequest Request() => new(new HostRef(HostKind.Tmux, "snd-one"), ["tmux", "attach"], "sindri ITM-1", TimeSpan.FromSeconds(3));

    [Fact(Timeout = 30_000)]
    public async Task The_rex_kind_prints_and_its_probe_says_why()
    {
        var viewer = Rex(new ViewerSection("rex"));

        var facts = await viewer.Probe(TestContext.Current.CancellationToken);
        var outcome = await viewer.Open(Request(), TestContext.Current.CancellationToken);

        Expect.Equal(("print", "Print", true, "file", null), (facts.Kind, facts.Label, facts.Present, facts.Source, facts.Problem));
        Expect.True(facts.Detail is { Line: null } detail && detail.Reason.Contains("aw-meta-launch", StringComparison.Ordinal) && detail.Reason.Contains("attach command", StringComparison.Ordinal), facts.Detail?.Reason ?? "no detail");
        Expect.Equal(ViewerOutcome.Skipped, outcome);
    }

    [Fact(Timeout = 30_000)]
    public async Task The_print_kind_keeps_its_probe_without_a_detail()
    {
        var facts = await Rex(new ViewerSection("print")).Probe(TestContext.Current.CancellationToken);

        Expect.Equal(new TerminalFacts("print", "Print", Present: true, "file", ConfigPath: null, Problem: null, Detail: null), facts);
    }

    [Fact(Timeout = 30_000)]
    public async Task A_launcher_file_with_the_rex_kind_is_used_from_the_file_and_opens_nothing()
    {
        var path = Path.Combine(_home, "launcher.json");
        await File.WriteAllTextAsync(path, """{ "schema": 1, "viewer": { "kind": "rex" } }""", TestContext.Current.CancellationToken);
        var catalog = new ReloadingAgentCatalog(path, LauncherStartup.Builtins());
        var detection = new DetectionInputs(static _ => null, static (_, _) => ValueTask.FromResult(false), static _ => ValueTask.FromResult(false), []);
        using var viewer = new ConfiguredViewer(catalog, Rex, detection);

        var facts = await viewer.Probe(TestContext.Current.CancellationToken);
        var outcome = await viewer.Open(Request(), TestContext.Current.CancellationToken);

        Expect.Equal(("print", "file", path, null, true), (facts.Kind, facts.Source, facts.ConfigPath, facts.Problem, facts.Present));
        Expect.True(facts.Detail is { } detail && detail.Reason.Contains("aw-meta-launch", StringComparison.Ordinal), facts.Detail?.Reason ?? "no detail");
        Expect.Equal((ViewerOutcomeKind.Skipped, "print", null), (outcome.Kind, outcome.ViewerKind, outcome.ViewerLabel));
    }
}
