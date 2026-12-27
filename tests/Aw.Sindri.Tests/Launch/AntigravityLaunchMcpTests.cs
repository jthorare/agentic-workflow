using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch;

/// <summary>An Antigravity agent names its launch: a plugin in a per-launch folder it is given, under a name of its own.</summary>
[Lane(TestLane.Integration)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class AntigravityLaunchMcpTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("aw-agy-mcp-").FullName;
    private readonly FakeSessionHost _host = new();

    private string Launched => Path.Combine(_dir, "home", "launch");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static string After(IReadOnlyList<string> argv, string flag) => argv[argv.ToList().IndexOf(flag) + 1];

    private Launcher Make(ISandboxLaunch? sandbox)
    {
        var agent = AgentEntries.ClaudeCode with { McpForm = McpForm.AntigravityPlugin, Open = ["{bin}", "--prompt-interactive", "{seed}"] };
        return new(new LauncherParts(new AgentCatalog([agent]), _ => _host, new FakeTerminalViewer(), new LauncherOptions(Path.Combine(_dir, "home")) { SindriHome = Path.Combine(_dir, "sindri") }, new FakeTimeProvider(KnownInstants.Epoch))
        {
            Sandbox = sandbox,
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            McpFor = static (_, _) => ValueTask.FromResult<McpTarget?>(new McpTarget("web", 7410)),
        });
    }

    private async Task<(LaunchRequest Request, IReadOnlyList<string> Argv)> Launch(ISandboxLaunch? sandbox)
    {
        var request = A.LaunchRequest().Unattended(new StepArgs(Model: null, Policy: null, new StepRef("scoping", "agent"))).InDirectory(_dir).Build();
        _ = await Make(sandbox).Launch(request, TestContext.Current.CancellationToken);
        return (request, Assert.Single(_host.Started).Argv);
    }

    [Fact]
    public async Task The_agent_is_given_a_folder_whose_sindri_launch_server_names_the_launch_and_the_plain_one_is_denied()
    {
        var (request, argv) = await Launch(sandbox: null);

        var folder = Path.Combine(Launched, "agy-" + request.Launch.Value);
        var plugin = Path.Combine(folder, ".agents", "plugins", "sindri-launch");
        Assert.Equal(folder, After(argv, "--add-dir"));
        Assert.Contains(argv, a => string.Equals(a, "--no-server", StringComparison.Ordinal));
        Assert.Equal("""{"permissions":{"deny":["mcp(sindri/*)"]}}""", After(argv, "--settings"));
        Assert.Equal("--prompt-interactive", argv[^2]);   // agy reads no flag after the prompt
        var server = JsonNode.Parse(await File.ReadAllTextAsync(Path.Combine(plugin, "mcp_config.json"), TestContext.Current.CancellationToken))!["mcpServers"]!["sindri-launch"]!;
        Assert.Equal("http://127.0.0.1:7410/sindri/mcp", (string?)server["url"]);
        Assert.Equal(request.Launch.Value, (string?)server["headers"]!["X-Sindri-Launch"]);
        Assert.Equal("web", (string?)server["headers"]!["X-Sindri-Repo"]);
        Assert.Contains("\"sindri-launch\"", await File.ReadAllTextAsync(Path.Combine(plugin, "plugin.json"), TestContext.Current.CancellationToken), StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_sandboxed_launch_stays_as_it_was()
    {
        var (_, argv) = await Launch(new FakeSandboxLaunch());

        Assert.DoesNotContain(argv, a => string.Equals(a, "--add-dir", StringComparison.Ordinal));
        Assert.False(Directory.Exists(Launched) && Directory.EnumerateDirectories(Launched, "agy-*").Any());
    }

    [Fact]
    public void A_step_s_own_settings_keep_their_permissions_and_gain_the_denial()
    {
        var argv = McpLaunchConfig.Join(["agy", "--settings", """{"permissions":{"allow":["mcp(sindri/*)"]}}""", "--print", "go"], ["--add-dir", "/l/agy", "--no-server"]);

        Assert.Equal(["agy", "--add-dir", "/l/agy", "--no-server", "--settings", """{"permissions":{"allow":["mcp(sindri/*)"],"deny":["mcp(sindri/*)"]}}""", "--print", "go"], argv);
    }

    [Fact]
    public void Another_form_s_arguments_stay_last() =>
        Assert.Equal(["claude", "go", "--mcp-config", "/f"], McpLaunchConfig.Join(["claude", "go"], ["--mcp-config", "/f"]));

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
