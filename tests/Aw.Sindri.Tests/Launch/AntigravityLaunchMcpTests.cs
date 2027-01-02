using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Aw.Sindri.Tests.Launch.Config;
using Aw.Sindri.Tests.Workflow.Effects;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>An Antigravity agent names its launch: a plugin in a per-launch folder it is given, under a name of its own.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class AntigravityLaunchMcpTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("aw-agy-mcp-").FullName;
    private readonly FakeSessionHost _host = new();
    private readonly List<string> _warnings = [];
    private TempGitRepo? _repo;

    private string Launched => Path.Combine(_dir, "home", "launch");

    public void Dispose()
    {
        Directory.Delete(_dir, recursive: true);
        _repo?.Dispose();
    }

    private static string After(IReadOnlyList<string> argv, string flag) => argv[argv.ToList().IndexOf(flag) + 1];

    private Launcher Make(ISandboxExecPort? sandbox)
    {
        var agent = AgentEntries.Antigravity with { McpForm = McpForm.AntigravityPlugin, Open = ["{bin}", "--prompt-interactive", "{seed}"] };   // the built-in entry's template
        return new(new LauncherParts(new AgentCatalog([agent]), _ => _host, new FakeTerminalViewer(), new LauncherOptions(Path.Combine(_dir, "home")) { SindriHome = Path.Combine(_dir, "sindri") }, new FakeTimeProvider(KnownInstants.Epoch))
        {
            Sandbox = sandbox,
            Warn = _warnings.Add,
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            McpFor = static (_, _) => ValueTask.FromResult<McpTarget?>(new McpTarget("web", 7410)),
        });
    }

    private async Task<(LaunchRequest Request, IReadOnlyList<string> Argv)> Launch(ISandboxExecPort? sandbox)
    {
        _repo = await TempGitRepo.Create();   // a card's open works in a worktree of its own
        _ = await _repo.Git("config", "core.hooksPath", Path.Combine(_repo.Path, ".git", "hooks"));
        var request = A.LaunchRequest().WithAgent(AgentEntries.Antigravity.Id).InDirectory(_repo.Path).Build();   // a card's open: no Step
        var result = await Make(sandbox).Launch(request, TestContext.Current.CancellationToken);
        Assert.True(result is StartedLaunch, result.ToString());
        var argv = Assert.Single(_host.Started).Argv;
        Assert.Contains(argv, a => string.Equals(a, "agy", StringComparison.Ordinal));
        return (request, [.. argv.SkipWhile(a => !string.Equals(a, "agy", StringComparison.Ordinal))]);   // what follows Sindri's own wrapper
    }

    [Fact]
    public async Task A_card_s_open_is_given_the_folder_that_names_the_launch_and_still_no_settings()
    {
        var (request, argv) = await Launch(sandbox: null);

        var folder = Path.Combine(Launched, "agy-" + request.Launch.Value);
        var plugin = Path.Combine(folder, ".agents", "plugins", "sindri-launch");
        // every flag before the prompt's own: agy reads none behind it, and the prompt stays right behind its flag
        Assert.Equal(["agy", "--add-dir", folder, "--no-server", "--dangerously-skip-permissions", "--prompt-interactive"], argv.Take(argv.Count - 1), StringComparer.Ordinal);
        Assert.StartsWith("Sindri item ", argv[^1], StringComparison.Ordinal);
        Assert.Contains(AntigravityLaunchMcp.ToolNote, argv[^1], StringComparison.Ordinal);
        Assert.Contains(_warnings, static w => w.Contains("aren't denied", StringComparison.Ordinal));
        var server = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(plugin, "mcp_config.json"), TestContext.Current.CancellationToken))!["mcpServers"]!["sindri-launch"]!;
        Assert.Equal("http://127.0.0.1:7410/sindri/mcp", (string?)server["url"]);
        Assert.Equal(request.Launch.Value, (string?)server["headers"]!["X-Sindri-Launch"]);
        Assert.Equal("web", (string?)server["headers"]!["X-Sindri-Repo"]);
        Assert.Contains("\"sindri-launch\"", await File.ReadAllTextAsync(Path.Combine(plugin, "plugin.json"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public void The_built_in_antigravity_entry_names_its_launch() =>
        Assert.Equal(McpForm.AntigravityPlugin, LauncherText.Entry(LauncherText.Strict("""{ "schema": 1 }"""), "antigravity").McpForm);

    [Fact]
    public async Task A_sandboxed_launch_stays_as_it_was()
    {
        var (_, argv) = await Launch(new FakeSandboxLaunch());

        Assert.DoesNotContain(argv, a => string.Equals(a, "--add-dir", StringComparison.Ordinal));
        Assert.DoesNotContain(AntigravityLaunchMcp.ToolNote, argv[^1], StringComparison.Ordinal);
        Assert.False(Directory.Exists(Launched) && Directory.EnumerateDirectories(Launched, "agy-*").Any());
    }

    [Fact]
    public void A_step_s_own_settings_keep_their_permissions_and_gain_the_denial()
    {
        var argv = McpLaunchConfig.Join(["agy", "--settings", """{"permissions":{"allow":["mcp(sindri/*)"]}}""", "--print", "go"], ["--add-dir", "/l/agy", "--no-server"], static _ => { });

        Assert.Equal(["agy", "--add-dir", "/l/agy", "--no-server", "--settings", """{"permissions":{"allow":["mcp(sindri/*)"],"deny":["mcp(sindri/*)"]}}""", "--print", "go"], argv);
    }

    [Theory]
    [InlineData("{broken")]
    [InlineData("/home/x/settings.json")]
    [InlineData("[]")]
    public void Settings_that_are_no_inline_object_stay_as_they_are_and_one_line_says_the_plain_server_is_not_denied(string settings)
    {
        var lines = new List<string>();

        var argv = McpLaunchConfig.Join(["agy", "--settings", settings, "--print", "go"], ["--add-dir", "/l/agy", "--no-server"], lines.Add);

        Assert.Equal(["agy", "--add-dir", "/l/agy", "--no-server", "--settings", settings, "--print", "go"], argv);
        Assert.Contains("aren't denied", Assert.Single(lines), StringComparison.Ordinal);
    }

    [Fact]
    public void Another_form_s_arguments_stay_last() =>
        Assert.Equal(["claude", "go", "--mcp-config", "/f"], McpLaunchConfig.Join(["claude", "go"], ["--mcp-config", "/f"], static _ => { }));

    [Fact]
    public async Task The_folder_goes_when_its_launch_is_swept_or_deleted()
    {
        var (request, argv) = await Launch(sandbox: null);
        var folder = After(argv, "--add-dir");

        Assert.Equal(0, McpLaunchConfig.Sweep(Launched, RealTime.NowOffset.AddDays(1), TimeSpan.FromHours(1), static _ => true));
        Assert.Equal(1, McpLaunchConfig.Sweep(Launched, RealTime.NowOffset.AddDays(1), TimeSpan.FromHours(1), static _ => false));
        Assert.False(Directory.Exists(folder));

        _ = McpLaunchConfig.Write(McpForm.AntigravityPlugin, Launched, request.Launch, new McpTarget("web", 7410));
        McpLaunchConfig.Delete(Launched, request.Launch);
        Assert.False(Directory.Exists(folder));
    }
}
