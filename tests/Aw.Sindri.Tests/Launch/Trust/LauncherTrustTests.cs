using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.Launch.Trust;

/// <summary>The launcher pre-trusts a claude-code Step's worktree before the session starts, and ends its sessions when serve stops.</summary>
[Lane(TestLane.Unit)]
[System.Runtime.Versioning.UnsupportedOSPlatform("windows")]
public sealed class LauncherTrustTests : IDisposable
{
    private readonly string _home = Directory.CreateTempSubdirectory("aw-launcher-trust-").FullName;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakeSessionHost _host = new();
    private readonly RecordingTrust _trust = new();
    private readonly List<LaunchId> _ended = [];

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private static readonly AgentEntry _antigravity = AgentEntries.Antigravity with { Open = ["{bin}", "--prompt-interactive", "{seed}"] };

    private Launcher Make(params AgentEntry[] entries) => Make(_trust, entries);

    private Launcher Make(IAgentTrust trust, params AgentEntry[] entries) =>
        new(new LauncherParts(new AgentCatalog(entries.Length == 0 ? [AgentEntries.ClaudeCode, _antigravity, AgentEntries.Cursor] : entries), _ => _host, new FakeTerminalViewer(), new LauncherOptions(_home), _clock)
        {
            ResolveBin = static (_, _) => ValueTask.FromResult<string?>(null),
            Trust = trust,
            EndLive = (launch, _) =>
            {
                _ended.Add(launch);
                return ValueTask.CompletedTask;
            },
        });

    private LaunchRequest Step(string agent = "claude-code") =>
        A.LaunchRequest().WithAgent(AgentId.From(agent)).Unattended(new StepArgs(Model: null, Policy: null, new StepRef("build", "agent"))).Build() with { Worktree = _home, RepoPath = _home };

    [Fact]
    public async Task A_claude_code_step_trusts_its_worktree_before_the_session_starts()
    {
        _trust.OnTrust = () => Expect.Equal(0, _host.Started.Count);

        var result = await Make().Launch(Step(), CancellationToken.None);

        Expect.True(result is StartedLaunch);
        Expect.Sequence([_home], _trust.Trusted);
    }

    [Fact]
    public async Task A_refused_trust_fails_the_launch_without_starting_a_session()
    {
        _trust.Failure = SindriErrors.LaunchTrustUnavailable.With("repair ~/.claude.json");

        var result = await Make().Launch(Step(), CancellationToken.None);

        Expect.True(result is FailedLaunch failed && failed.Error.Code == SindriErrors.LaunchTrustUnavailable.Code);
        Expect.Equal(0, _host.Started.Count);
    }

    [Fact]
    public async Task An_attended_antigravity_card_open_in_a_worktree_trusts_its_worktree_before_the_session_starts()
    {
        _trust.OnTrust = () => Expect.Equal(0, _host.Started.Count);
        var request = A.LaunchRequest().WithAgent(AgentEntries.Antigravity.Id).InDirectory(_home).InWorktree(_home).Build();

        var result = await Make().Launch(request, CancellationToken.None);

        Expect.True(result is StartedLaunch);
        Expect.Sequence([_home], _trust.Trusted);
    }

    [Fact]
    public async Task An_antigravity_step_trusts_its_worktree_before_the_session_starts()
    {
        _trust.OnTrust = () => Expect.Equal(0, _host.Started.Count);
        var step = new StepArgs(Model: null, new StepPolicy([], StepPermissionMode.Default, _home), new StepRef("build", "agent"));
        var request = A.LaunchRequest().WithAgent(_antigravity.Id).Unattended(step).Build() with { Worktree = _home, RepoPath = _home };

        var result = await Make().Launch(request, CancellationToken.None);

        Expect.True(result is StartedLaunch);
        Expect.Sequence([_home], _trust.Trusted);
    }

    [Fact]
    public async Task An_attended_claude_code_open_in_a_worktree_trusts_its_worktree()
    {
        var request = A.LaunchRequest().WithAgent(AgentEntries.ClaudeCode.Id).InDirectory(_home).InWorktree(_home).Build();

        var result = await Make().Launch(request, CancellationToken.None);

        Expect.True(result is StartedLaunch);
        Expect.Sequence([_home], _trust.Trusted);
    }

    [Fact]
    public async Task Launching_antigravity_updates_only_antigravity_settings_and_ignores_broken_claude_config()
    {
        var claudeConfig = Path.Combine(_home, ".claude.json");
        var agyConfig = Path.Combine(_home, ".gemini", "antigravity-cli", "settings.json");
        await File.WriteAllTextAsync(claudeConfig, "{broken", TestContext.Current.CancellationToken);
        var trust = new CompositeAgentTrust(new ClaudeCodeTrust(claudeConfig), new AntigravityTrust(agyConfig));
        var request = A.LaunchRequest().WithAgent(_antigravity.Id).InDirectory(_home).InWorktree(_home).Build();

        var result = await Make(trust).Launch(request, TestContext.Current.CancellationToken);

        Expect.True(result is StartedLaunch);
        Expect.Equal("{broken", await File.ReadAllTextAsync(claudeConfig, TestContext.Current.CancellationToken));
        var agy = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(agyConfig, TestContext.Current.CancellationToken))!;
        Assert.Contains(_home.TrimEnd('/'), (agy["trustedWorkspaces"] as JsonArray ?? []).Select(static n => n?.GetValue<string>()), StringComparer.Ordinal);
    }

    [Fact]
    public async Task Launching_claude_code_updates_only_claude_config_and_ignores_broken_antigravity_settings()
    {
        var claudeConfig = Path.Combine(_home, ".claude.json");
        var agyConfig = Path.Combine(_home, ".gemini", "antigravity-cli", "settings.json");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(agyConfig)!);   // why: agyConfig sits in a subdirectory
        await File.WriteAllTextAsync(agyConfig, """{"trustedWorkspaces":null}""", TestContext.Current.CancellationToken);
        var trust = new CompositeAgentTrust(new ClaudeCodeTrust(claudeConfig), new AntigravityTrust(agyConfig));

        var result = await Make(trust).Launch(Step(), TestContext.Current.CancellationToken);

        Expect.True(result is StartedLaunch);
        Expect.Equal("""{"trustedWorkspaces":null}""", await File.ReadAllTextAsync(agyConfig, TestContext.Current.CancellationToken));
        var claude = (JsonObject)JsonNode.Parse(await File.ReadAllTextAsync(claudeConfig, TestContext.Current.CancellationToken))!;
        Expect.True(claude["projects"]?[_home.TrimEnd('/')]?["hasTrustDialogAccepted"]?.GetValue<bool>() == true);
    }

    [Fact]
    public async Task Launching_antigravity_fails_when_settings_trustedWorkspaces_is_not_an_array()
    {
        var claudeConfig = Path.Combine(_home, ".claude.json");
        var agyConfig = Path.Combine(_home, ".gemini", "antigravity-cli", "settings.json");
        _ = Directory.CreateDirectory(Path.GetDirectoryName(agyConfig)!);   // why: agyConfig sits in a subdirectory
        await File.WriteAllTextAsync(agyConfig, """{"trustedWorkspaces":null}""", TestContext.Current.CancellationToken);
        var trust = new CompositeAgentTrust(new ClaudeCodeTrust(claudeConfig), new AntigravityTrust(agyConfig));
        var request = A.LaunchRequest().WithAgent(_antigravity.Id).InDirectory(_home).InWorktree(_home).Build();

        var result = await Make(trust).Launch(request, TestContext.Current.CancellationToken);

        Expect.True(result is FailedLaunch failed && failed.Error.Code == SindriErrors.LaunchTrustUnavailable.Code);
        Expect.Equal(0, _host.Started.Count);
        Expect.Equal("""{"trustedWorkspaces":null}""", await File.ReadAllTextAsync(agyConfig, TestContext.Current.CancellationToken));
        Assert.False(File.Exists(claudeConfig));
    }

    [Fact]
    public async Task Another_agent_and_a_human_open_trust_nothing()
    {
        _ = await Make().Launch(Step("cursor"), CancellationToken.None);
        _ = await Make().Launch(A.LaunchRequest().Build(), CancellationToken.None);

        Expect.Equal(0, _trust.Trusted.Count);
    }

    [Fact]
    public async Task Stop_all_ends_every_tmux_session_it_launched_and_records_each()
    {
        var launcher = Make();
        var one = Step() with { Launch = LaunchId.For(new Guid(1, 0, 0, new byte[8])) };
        var two = Step() with { Launch = LaunchId.For(new Guid(2, 0, 0, new byte[8])) };
        _ = await launcher.Launch(one, CancellationToken.None);
        _ = await launcher.Launch(two, CancellationToken.None);

        var count = await launcher.StopAll([one.Launch, two.Launch], CancellationToken.None);

        Expect.Equal(2, count);
        Expect.Equal(0, _host.LiveCount);
        Expect.Equal(2, _ended.Count);
    }

    [Fact]
    public async Task Stop_all_leaves_a_session_it_was_not_given_running()
    {
        var launcher = Make();
        var one = Step() with { Launch = LaunchId.For(new Guid(1, 0, 0, new byte[8])) };
        var two = Step() with { Launch = LaunchId.For(new Guid(2, 0, 0, new byte[8])) };
        _ = await launcher.Launch(one, CancellationToken.None);
        _ = await launcher.Launch(two, CancellationToken.None);

        var count = await launcher.StopAll([two.Launch], CancellationToken.None);

        Expect.Equal(1, count);
        Expect.Equal(1, _host.LiveCount);   // issue 6025: the agent goes on when Sindri stops
        Expect.Sequence([two.Launch], _ended);
    }

    [Fact]
    public async Task Stop_all_ends_a_session_that_a_process_before_this_one_started()
    {
        var launch = Step();
        _ = await Make().Launch(launch, CancellationToken.None);

        var count = await Make().StopAll([launch.Launch], CancellationToken.None);   // a new launcher: it remembers no start

        Expect.Equal(1, count);
        Expect.Equal(0, _host.LiveCount);
        Expect.Sequence([launch.Launch], _ended);
    }

    [Fact]
    public async Task Stop_all_with_nothing_to_end_is_zero() =>
        Expect.Equal(0, await Make().StopAll([], CancellationToken.None));

    private sealed class RecordingTrust : IAgentTrust
    {
        public List<string> Trusted { get; } = [];

        public Error? Failure { get; set; }

        public Action? OnTrust { get; set; }

        public ValueTask<Result<Unit>> Trust(string directory, CancellationToken cancellationToken)
        {
            OnTrust?.Invoke();
            Trusted.Add(directory);
            return ValueTask.FromResult(Failure is { } failure ? failure : Results.Ok());
        }

        public ValueTask<Result<Unit>> Untrust(string directory, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Ok());
    }
}
