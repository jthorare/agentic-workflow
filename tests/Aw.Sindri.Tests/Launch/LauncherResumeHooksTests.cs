using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Workflow.Effects;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>A resumed session is a person's own, and reports its turns so that a waiting message can wait for one to end (issue 6682).</summary>
[Lane(TestLane.Integration)]
public sealed class LauncherResumeHooksTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakeSessionHost _host = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose() => _home.Dispose();

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_resumed_session_gets_the_turn_hooks_and_no_permission_rules()
    {
        var (launcher, files) = Start();

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(A.LaunchRequest().InDirectory(_home.Path).Build() with { Mode = LaunchMode.Resume, Resume = SessionId.From("5e55e55e-0000-4000-8000-000000000001") }, Token));

        var argv = Assert.Single(_host.Started).Argv.ToList();
        var settings = argv.IndexOf("--settings");
        Assert.True(settings >= 0);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(argv[settings + 1], Token));
        Assert.False(document.RootElement.TryGetProperty("permissions", out _));
        var hooks = document.RootElement.GetProperty("hooks");
        Assert.Equal("resume", hooks.GetProperty("SessionStart")[0].GetProperty("matcher").GetString());
        Assert.True(hooks.TryGetProperty("Stop", out _));
        Assert.True(files.ReportsTurnEnds(A.FirstLaunchId));
        var onAnyStart = hooks.GetProperty("SessionStart").EnumerateArray().Where(static g => !g.TryGetProperty("matcher", out _)).ToList();
        Assert.Contains(".started", Assert.Single(onAnyStart).GetProperty("hooks")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
    }

    // why: the one hook lets Sindri hear that the session started; it reports no turns
    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_session_a_person_opens_fresh_gets_only_the_start_hook()
    {
        var (launcher, files) = Start();

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(A.LaunchRequest().InDirectory(_home.Path).Build(), Token));

        var argv = Assert.Single(_host.Started).Argv.ToList();
        var settings = argv.IndexOf("--settings");
        Assert.True(settings >= 0);
        using var document = JsonDocument.Parse(await File.ReadAllTextAsync(argv[settings + 1], Token));
        var hooks = Assert.Single(document.RootElement.GetProperty("hooks").EnumerateObject().ToList());
        Assert.Equal("SessionStart", hooks.Name);
        Assert.Contains(".started", hooks.Value[0].GetProperty("hooks")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.False(files.Started(A.FirstLaunchId));   // nothing is typed into it until that hook ran
        Assert.False(files.ReportsTurnEnds(A.FirstLaunchId));
    }

    [Fact]
    public async Task A_session_whose_start_hook_cannot_be_written_starts_and_is_still_waited_for()
    {
        var (launcher, files) = Start();
        // why: a directory where the settings file goes, so the write fails
        _ = Directory.CreateDirectory(Path.Combine(new LauncherOptions(_home.Path).PolicyDirectory, A.FirstLaunchId.Value + ".start.json"));

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(A.LaunchRequest().InDirectory(_home.Path).Build(), Token));

        Assert.DoesNotContain("--settings", Assert.Single(_host.Started).Argv, StringComparer.Ordinal);
        Assert.False(files.Started(A.FirstLaunchId));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task An_attended_antigravity_card_open_writes_turn_hooks_and_notes_reporting(bool withMcp)
    {
        var (launcher, files) = StartAntigravity(withMcp);
        var request = A.LaunchRequest().WithAgent(AgentEntries.Antigravity.Id).InDirectory(_home.Path).Build() with { Opening = "You are the agent of board card crd_1." };

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(request, Token));

        var argv = Assert.Single(_host.Started).Argv.SkipWhile(static a => !string.Equals(a, "agy", StringComparison.Ordinal)).ToList();
        _ = Assert.Single(argv, static a => string.Equals(a, "--add-dir", StringComparison.Ordinal));
        var addDir = argv.IndexOf("--add-dir");
        var prompt = argv.IndexOf("--prompt-interactive");
        Assert.True(addDir > 0 && addDir < prompt, string.Join(' ', argv));
        var plugin = Path.Combine(argv[addDir + 1], ".agents", "plugins", "sindri-launch");
        Assert.True(File.Exists(Path.Combine(plugin, "plugin.json")));
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(Path.Combine(plugin, "hooks.json"), Token));
        var hooks = doc.RootElement.GetProperty("aw:sindri-turn-hooks");
        Assert.Contains(LaunchFiles.StartedSuffix, hooks.GetProperty("SessionStart")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.Contains(LaunchFiles.TurnEndedSuffix, hooks.GetProperty("Stop")[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.True(hooks.TryGetProperty("PreInvocation", out _));
        Assert.True(files.ReportsTurnEnds(A.FirstLaunchId));
        Assert.False(files.Started(A.FirstLaunchId));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task An_attended_antigravity_resume_writes_turn_hooks_with_resumed_session_start()
    {
        var (launcher, files) = StartAntigravity(withMcp: true);
        var request = A.LaunchRequest().WithAgent(AgentEntries.Antigravity.Id).InDirectory(_home.Path).Build() with { Mode = LaunchMode.Resume, Resume = SessionId.From("5e55e55e-0000-4000-8000-000000000001") };

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(request, Token));

        var argv = Assert.Single(_host.Started).Argv.SkipWhile(static a => !string.Equals(a, "agy", StringComparison.Ordinal)).ToList();
        var addDir = argv.IndexOf("--add-dir");
        Assert.True(addDir > 0 && addDir < argv.IndexOf("--conversation"), string.Join(' ', argv));
        var hooksPath = Path.Combine(argv[addDir + 1], ".agents", "plugins", "sindri-launch", "hooks.json");
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(hooksPath, Token));
        var hooks = doc.RootElement.GetProperty("aw:sindri-turn-hooks");
        var starts = hooks.GetProperty("SessionStart").EnumerateArray().Select(static h => h.GetProperty("command").GetString() ?? string.Empty).ToList();
        Assert.Contains(starts, static c => c.Contains(LaunchFiles.TurnEndedSuffix, StringComparison.Ordinal));
        Assert.Contains(starts, static c => c.Contains(LaunchFiles.StartedSuffix, StringComparison.Ordinal));
        Assert.True(hooks.TryGetProperty("Stop", out _));
        Assert.True(files.ReportsTurnEnds(A.FirstLaunchId));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task An_attended_antigravity_open_without_opening_gets_only_the_start_hook()
    {
        var (launcher, files) = StartAntigravity(withMcp: true);
        var request = A.LaunchRequest().WithAgent(AgentEntries.Antigravity.Id).InDirectory(_home.Path).Build();

        _ = Assert.IsType<StartedLaunch>(await launcher.Launch(request, Token));

        var argv = Assert.Single(_host.Started).Argv.SkipWhile(static a => !string.Equals(a, "agy", StringComparison.Ordinal)).ToList();
        var hooksPath = Path.Combine(argv[argv.IndexOf("--add-dir") + 1], ".agents", "plugins", "sindri-launch", "hooks.json");
        using var doc = JsonDocument.Parse(await File.ReadAllTextAsync(hooksPath, Token));
        var hooks = doc.RootElement.GetProperty("aw:sindri-turn-hooks");
        var only = Assert.Single(hooks.EnumerateObject().ToList());
        Assert.Equal("SessionStart", only.Name);
        Assert.Contains(LaunchFiles.StartedSuffix, only.Value[0].GetProperty("command").GetString(), StringComparison.Ordinal);
        Assert.False(files.Started(A.FirstLaunchId));
        Assert.False(files.ReportsTurnEnds(A.FirstLaunchId));
    }

    [Fact]
    [System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
    public async Task A_sandboxed_attended_antigravity_card_open_notes_hooks_without_adding_add_dir()
    {
        using var repo = await TempGitRepo.Create();
        _ = await repo.Git("config", "core.hooksPath", Path.Combine(repo.Path, ".git", "hooks"));
        var (launcher, files) = StartAntigravity(withMcp: true, sandbox: new FakeSandboxLaunch());
        var request = A.LaunchRequest().WithAgent(AgentEntries.Antigravity.Id).InDirectory(repo.Path).Build() with { Opening = "You are the agent of board card crd_1." };

        var result = await launcher.Launch(request, Token);

        Assert.True(result is StartedLaunch, result.ToString());
        var argv = Assert.Single(_host.Started).Argv;
        Assert.DoesNotContain("--add-dir", argv, StringComparer.Ordinal);
        Assert.True(files.ReportsTurnEnds(A.FirstLaunchId));
        Assert.False(files.Started(A.FirstLaunchId));
    }

    private (Launcher Launcher, LaunchFileStore Files) Start()
    {
        var options = new LauncherOptions(_home.Path);
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([AgentEntries.ClaudeCode]), _ => _host, new FakeTerminalViewer(), options, new FakeTimeProvider(KnownInstants.Epoch))
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
        });
        return (launcher, new LaunchFileStore(options));
    }

    private (Launcher Launcher, LaunchFileStore Files) StartAntigravity(bool withMcp, ISandboxExecPort? sandbox = null)
    {
        var options = new LauncherOptions(_home.Path) { SindriHome = Path.Combine(_home.Path, "sindri") };
        var agent = AgentEntries.Antigravity with
        {
            McpForm = McpForm.AntigravityPlugin,
            Open = ["{bin}", "--prompt-interactive", "{seed}"],
            Resume = ["{bin}", "--conversation", "{sessionId}"],
        };
        var launcher = new Launcher(new LauncherParts(new AgentCatalog([agent]), _ => _host, new FakeTerminalViewer(), options, new FakeTimeProvider(KnownInstants.Epoch))
        {
            Sandbox = sandbox,
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            McpFor = withMcp ? static (_, _) => ValueTask.FromResult<McpTarget?>(new McpTarget("web", 7410)) : static (_, _) => ValueTask.FromResult<McpTarget?>(null),
        });
        return (launcher, new LaunchFileStore(options));
    }
}
