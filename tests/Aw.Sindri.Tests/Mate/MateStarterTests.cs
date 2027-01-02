using Aw.Kernel;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Mate;

/// <summary>
/// Multi-harness Mate launching and full-owner tool policy: MateStarter reads the live profile's
/// <c lang="text">workflow.agent.target</c> (<c lang="text">antigravity</c>, <c lang="text">codex</c>, or
/// <c lang="text">claude-code</c> by default), stages the harness's MCP and workspace instructions files without
/// leaking secrets, leaves <c lang="text">AW_SINDRI_ONEOFF</c> unset so the Mate acts with full owner CLI auth,
/// and <see cref="MateToolPolicy"/> exposes every Sindri MCP tool.
/// </summary>
public sealed class MateStarterTests : IDisposable
{
    private static readonly AgentEntry _claude = new(AgentId.From("claude-code"), Label: "Claude Code", Bin: "claude", ProcessName: "claude", Transcripts: null, Resume: null);
    private static readonly AgentEntry _antigravity = new(AgentId.From("antigravity"), Label: "Antigravity", Bin: "agy", ProcessName: "agy", Transcripts: null, Resume: null);
    private static readonly AgentEntry _codex = new(AgentId.From("codex"), Label: "Codex", Bin: "codex", ProcessName: "codex", Transcripts: null, Resume: null);

    private readonly string _home = Directory.CreateTempSubdirectory("aw-mate-starter-").FullName;
    private readonly FakeSessionHost _host = new();
    private readonly FakeEnvironment _environment = new();
    private readonly MateLaunchRegistry _launch;

    public MateStarterTests()
    {
        _launch = new MateLaunchRegistry(new LauncherOptions(_home));
    }

    public void Dispose() => Directory.Delete(_home, recursive: true);

    private static InMemoryProfiles ProfileWith(AgentId? target) => new()
    {
        Live = new LoadedProfile(
            new SindriProfile(1, "owner", Workflow: target is null ? null : new WorkflowSettings(Agent: new WorkflowAgentSettings(Target: target))),
            ProfileHash.From(new string('a', 64)),
            "/tmp/profile.yaml"),
    };

    private MateStarter Starter(IProfileSource? profiles, IMateRexHost? rex = null, params AgentEntry[] entries) =>
        new(new MateFolder(new FakeSindriHome(_home)), _launch, new FixedAgentCatalog(entries.Length > 0 ? entries : [_claude, _antigravity, _codex]), _environment, _host, rex, new MateOwnerChoices(profiles, standing: null));

    [Fact, Trait("Lane", "unit")]
    public async Task Antigravity_target_launches_agy_with_agents_md_and_workspace_plugin_mcp_config()
    {
        var ct = TestContext.Current.CancellationToken;
        _environment.Set("HOME", "/Users/owner");
        _environment.Set("PATH", "/usr/local/bin:/usr/bin");
        _environment.Set("GEMINI_API_KEY", "test-key");
        var starter = Starter(ProfileWith(AgentId.From("antigravity")));

        var started = await starter.Start(4321, resume: null, choice: null, ct);

        Assert.False(started.IsError);
        var session = Assert.Single(_host.Started);
        Assert.Equal(AgentId.From("antigravity"), session.Agent);
        Assert.Equal(["agy"], session.Argv);
        Assert.Equal("/Users/owner", session.Env["HOME"]);
        Assert.Equal("/usr/local/bin:/usr/bin", session.Env["PATH"]);
        Assert.Equal("test-key", session.Env["GEMINI_API_KEY"]);
        Assert.False(session.Env.ContainsKey("AW_SINDRI_ONEOFF"));
        Assert.Equal("truecolor", session.Env["COLORTERM"]);

        var mateDir = Path.Combine(_home, "mate");
        var agentsMd = await File.ReadAllTextAsync(Path.Combine(mateDir, "AGENTS.md"), ct);
        Assert.Contains("Orchestrator Mate", agentsMd, StringComparison.Ordinal);
        Assert.Contains("sindri-mate_sindri", agentsMd, StringComparison.Ordinal);

        var pluginJson = await File.ReadAllTextAsync(Path.Combine(mateDir, ".agents", "plugins", "sindri-mate", "plugin.json"), ct);
        Assert.Contains("\"sindri-mate\"", pluginJson, StringComparison.Ordinal);

        var mcpConfig = await File.ReadAllTextAsync(Path.Combine(mateDir, ".agents", "plugins", "sindri-mate", "mcp_config.json"), ct);
        Assert.Contains("http://127.0.0.1:4321/sindri/mate/mcp", mcpConfig, StringComparison.Ordinal);

        var secret = _launch.Current!.Secret.Value;   // why: Start minted the launch credentials above
        Assert.DoesNotContain(secret, agentsMd, StringComparison.Ordinal);
        Assert.DoesNotContain(secret, mcpConfig, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Antigravity_target_in_rex_launches_agy_with_truecolor_and_full_owner_env()
    {
        var ct = TestContext.Current.CancellationToken;
        var rex = new CapturingRexHost();
        var starter = Starter(ProfileWith(AgentId.From("antigravity")), rex);

        var started = await starter.Start(4455, resume: null, choice: null, ct);

        Assert.False(started.IsError);
        Assert.Empty(_host.Started);
        Assert.Equal(Path.Combine(_home, "mate"), rex.LastWorkDir);
        Assert.Equal(["agy"], rex.LastArgv);
        Assert.Equal("xterm-256color", rex.LastEnv?["TERM"]);
        Assert.Equal("truecolor", rex.LastEnv?["COLORTERM"]);
        Assert.False(rex.LastEnv!.ContainsKey("AW_SINDRI_ONEOFF"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Codex_target_launches_codex_with_toml_mcp_override_and_agents_md()
    {
        var ct = TestContext.Current.CancellationToken;
        _environment.Set("HOME", "/Users/owner");
        _environment.Set("CODEX_HOME", "/Users/owner/.codex");
        _environment.Set("OPENAI_API_KEY", "sk-test");
        var starter = Starter(ProfileWith(AgentId.From("codex")));

        var started = await starter.Start(4567, resume: null, choice: null, ct);

        Assert.False(started.IsError);
        var session = Assert.Single(_host.Started);
        Assert.Equal(AgentId.From("codex"), session.Agent);
        Assert.Equal(["codex", "-c", "mcp_servers.sindri.url=\"http://127.0.0.1:4567/sindri/mate/mcp\""], session.Argv);
        Assert.Equal("/Users/owner/.codex", session.Env["CODEX_HOME"]);
        Assert.Equal("sk-test", session.Env["OPENAI_API_KEY"]);

        var agentsMd = await File.ReadAllTextAsync(Path.Combine(_home, "mate", "AGENTS.md"), ct);
        Assert.Contains("Orchestrator Mate", agentsMd, StringComparison.Ordinal);
        Assert.False(Directory.Exists(Path.Combine(_home, "mate", ".agents")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Claude_code_target_preserves_claude_mcp_flags()
    {
        var ct = TestContext.Current.CancellationToken;
        var started = await Starter(ProfileWith(AgentId.From("claude-code"))).Start(4111, resume: null, choice: null, ct);

        Assert.False(started.IsError);
        var session = Assert.Single(_host.Started);
        Assert.Equal(AgentId.From("claude-code"), session.Agent);
        Assert.Equal("claude", session.Argv[0]);
        Assert.Equal("--mcp-config", session.Argv[1]);
        Assert.Equal(Path.Combine(_home, "mate", "mcp.json"), session.Argv[2]);
        Assert.Equal("--strict-mcp-config", session.Argv[3]);
        Assert.Equal("--append-system-prompt", session.Argv[4]);
        Assert.Contains("Orchestrator Mate", session.Argv[5], StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Missing_profile_or_empty_target_falls_back_to_claude_code()
    {
        var ct = TestContext.Current.CancellationToken;
        var missingProfile = await Starter(new InMemoryProfiles()).Start(4222, resume: null, choice: null, ct);

        Assert.False(missingProfile.IsError);
        var first = Assert.Single(_host.Started);
        Assert.Equal(AgentId.From("claude-code"), first.Agent);
        Assert.Equal("claude", first.Argv[0]);
        Assert.Contains("--strict-mcp-config", first.Argv, StringComparer.Ordinal);

        _ = await _host.Stop(new HostRef(HostKind.Tmux, "snd-mate"), ct);

        var nullTarget = await Starter(ProfileWith(target: null)).Start(4223, resume: null, choice: null, ct);

        Assert.False(nullTarget.IsError);
        Assert.Equal(2, _host.Started.Count);
        Assert.Equal(AgentId.From("claude-code"), _host.Started[1].Agent);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Missing_catalog_entry_for_resolved_target_returns_mate_start_failed()
    {
        var ct = TestContext.Current.CancellationToken;
        var starter = Starter(ProfileWith(AgentId.From("antigravity")), rex: null, _claude);

        var started = await starter.Start(4321, resume: null, choice: null, ct);

        Assert.True(started.IsError);
        Assert.Equal("SND-MATE-002", started.Error.Code);
        Assert.Contains("antigravity", started.Error.Message, StringComparison.Ordinal);
        Assert.Null(_launch.Current);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("cursor")]
    [InlineData("agent-of-the-owner")]
    public async Task An_agent_without_a_mate_command_line_is_refused_before_anything_is_made(string name)
    {
        var agent = new AgentEntry(AgentId.From(name), Label: name, Bin: name, ProcessName: name, Transcripts: null, Resume: null);
        var starter = Starter(profiles: null, rex: null, _claude, agent);

        var started = await starter.Start(4321, resume: null, new MateChoice(agent.Id, Model: null), TestContext.Current.CancellationToken);

        Assert.True(started.IsError);
        Assert.Equal("SND-MATE-002", started.Error.Code);
        Assert.Contains(name, started.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_host.Started);
        Assert.Null(_launch.Current);
        Assert.False(Directory.Exists(Path.Combine(_home, "mate")));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_profile_that_observes_pull_requests_starts_the_mate_watching()
    {
        var profiles = new InMemoryProfiles
        {
            Live = new LoadedProfile(
                new SindriProfile(1, "owner", Workflow: new WorkflowSettings(Poll: new PollSettings(ObserveBoardPrs: true))),
                ProfileHash.From(new string('a', 64)),
                "/tmp/profile.yaml"),
        };

        var started = await Starter(profiles).Start(4111, resume: null, choice: null, TestContext.Current.CancellationToken);

        Assert.False(started.IsError);
        var argv = Assert.Single(_host.Started).Argv;
        Assert.Contains("sindri mate watch --until-event --json", argv[5], StringComparison.Ordinal);
        Assert.Equal("Start the Sindri event watch now, as your instructions describe.", argv[^1]);
    }

    [Fact, Trait("Lane", "unit")]
    public void Mate_tool_policy_allows_full_owner_tools_and_rejects_blank_names()
    {
        string[] expectedAllowed =
        [
            "context_query", "context_node", "context_neighbors",
            "workflow_replace", "workflow_activate", "workflow_validate", "workflow_run", "workflow_rerun", "workflow_delete",
            "worktree_create", "worktree_list", "worktree_release", "pr_wait", "workflow_wait", "workflow_call",
            "connection_list", "connection_get", "connection_add", "connection_signin", "connection_test", "connection_remove",
            "toolkit_list", "toolkit_create", "toolkit_build", "toolkit_start", "toolkit_stop", "toolkit_pause", "toolkit_resume", "toolkit_calls",
            "toolkit__custom__run",
            "resources_list", "resources_purge",
            "agents_start", "agents_worktree_remove",
        ];

        Assert.All(expectedAllowed, tool => Assert.True(MateToolPolicy.Allows(tool), tool + " should be allowed"));
        Assert.False(MateToolPolicy.Allows(string.Empty));
        Assert.False(MateToolPolicy.Allows("   "));
    }

    private sealed class CapturingRexHost : IMateRexHost
    {
        public string? LastWorkDir { get; private set; }

        public IReadOnlyList<string>? LastArgv { get; private set; }

        public IReadOnlyDictionary<string, string>? LastEnv { get; private set; }

        public ValueTask<MateRexBlock?> Find(CancellationToken cancellationToken) => ValueTask.FromResult<MateRexBlock?>(null);

        public ValueTask<bool?> Presence(CancellationToken cancellationToken) => ValueTask.FromResult<bool?>(false);

        public ValueTask<Result<MateRexBlock?>> Start(string workDir, IReadOnlyList<string> argv, IReadOnlyDictionary<string, string> env, CancellationToken cancellationToken)
        {
            LastWorkDir = workDir;
            LastArgv = argv;
            LastEnv = env;
            return ValueTask.FromResult(Results.Success<MateRexBlock?>(new MateRexBlock("session:01a2951f-49fe-7887-b000-c1ea7b801a23", "block:01a2951f-49fe-79e7-84b0-b9300f3a87e0")));
        }

        public ValueTask Stop(CancellationToken cancellationToken) => ValueTask.CompletedTask;
    }
}
