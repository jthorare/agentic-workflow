using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch.Forms;

/// <summary>The L-17 forms: an unattended Open adds the Step's model and policy arguments after the expanded open template, and nothing else ever does.</summary>
public sealed class StepFormsTests
{
    private const string Uuid = "0b1f6c3e-52d4-4c7a-9a58-3d1e7f9a2b10";
    private const string Settings = "/home/sindri/launch/policy/LCH-1.settings.json";

    private static readonly StepRef _ref = new("build", "agent");

    private static ArgvInputs Inputs(StepArgs? step = null, string? settings = null) =>
        new(A.FirstItemId, "/work/repo", "sindri step", ArgvBuilder.Seed(A.FirstItemId), SessionId.From(Uuid), Step: step, PolicyFilePath: settings);

    private static StepArgs Model(string id) => new(Model: id, Policy: null, _ref);

    private static StepArgs Policy(StepPermissionMode mode, string? writable = "/work/repo/.claude/worktrees/sindri-1") =>
        new(Model: null, new StepPolicy(["Read", "Grep"], mode, writable), _ref);

    [Fact, Trait("Lane", "unit")]
    public void Antigravity_prints_one_turn_with_only_expressible_permissions()
    {
        var entry = Config.LauncherText.Entry(Config.LauncherText.Strict("""{ "schema": 1 }"""), "antigravity");
        var policy = new StepPolicy(["Bash(sindri workflow complete:*)", "Bash(git status:*)"], StepPermissionMode.Default, "/work/repo");
        var step = new StepArgs("model-id", policy, _ref);
        var args = ArgvBuilder.Build(entry, LaunchMode.Open, Inputs(step)).Value;
        Assert.Equal("agy", args[0]);
        Assert.Equal("--print", args[^2]);
        Assert.Equal(Inputs().Seed, args[^1]);
        Assert.Contains("model-id", args, StringComparer.Ordinal);
        Assert.Contains(args, static a => a.Contains("command(sindri workflow complete)", StringComparison.Ordinal));
        Assert.Contains("--disable-slash-commands", args, StringComparer.Ordinal);
        Assert.DoesNotContain("--prompt-interactive", args, StringComparer.Ordinal);
        Assert.True(ArgvBuilder.Build(entry, LaunchMode.Open, Inputs(step with { Policy = policy with { AllowedTools = ["Bash(*)"] } })).IsError);
    }

    [Fact, Trait("Lane", "unit")]
    public void Antigravity_allows_turn_markers_and_stays_interactive_for_skill_steps()
    {
        var entry = Config.LauncherText.Entry(Config.LauncherText.Strict("""{ "schema": 1 }"""), "antigravity");
        var policy = new StepPolicy(["Bash(sindri workflow complete:*)", "mcp__sindri"], StepPermissionMode.Default, "/work/repo", TurnMarkers: true);
        var step = new StepArgs(Model: null, policy, _ref);

        var built = ArgvBuilder.Build(entry, LaunchMode.Open, Inputs(step));

        Assert.True(built.IsSuccess, built.IsError ? built.Error.Message : null);
        Assert.Equal("agy", built.Value[0]);
        Assert.Equal("--settings", built.Value[1]);
        Assert.Contains("mcp(sindri/*)", built.Value[2], StringComparison.Ordinal);
        Assert.Contains("mcp(sindri-launch/*)", built.Value[2], StringComparison.Ordinal);
        Assert.Contains("\"enableTerminalSandbox\":false", built.Value[2], StringComparison.Ordinal);
        Assert.Contains("\"allowNonWorkspaceAccess\":true", built.Value[2], StringComparison.Ordinal);
        Assert.Contains("--dangerously-skip-permissions", built.Value, StringComparer.Ordinal);
        Assert.DoesNotContain("--disable-slash-commands", built.Value, StringComparer.Ordinal);
        Assert.DoesNotContain("--print", built.Value, StringComparer.Ordinal);
        Assert.Equal("--prompt-interactive", built.Value[^2]);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_codex_entry_refuses_denied_paths_it_cannot_express()
    {
        var step = new StepArgs(Model: null, new StepPolicy([], StepPermissionMode.Default, WritablePath: null, ["/work/other"]), _ref);

        var built = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs(step));

        Assert.True(built.IsError);
        Assert.Equal("SND-LAUNCH-013", built.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_claude_entry_accepts_denied_paths_through_its_settings_file()
    {
        var step = new StepArgs(Model: null, new StepPolicy([], StepPermissionMode.Default, WritablePath: null, ["/work/other"]), _ref);

        Assert.False(ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs(step, Settings)).IsError);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("claude-code", "--dangerously-skip-permissions")]
    [InlineData("codex", "--dangerously-bypass-approvals-and-sandbox")]
    [InlineData("cursor", "--yolo")]
    [InlineData("antigravity", "--dangerously-skip-permissions")]
    public void Every_built_in_launches_without_permission_prompts(string agent, string flag)
    {
        var entry = Config.LauncherText.Entry(Config.LauncherText.Strict("""{ "schema": 1 }"""), agent);

        var open = ArgvBuilder.Build(entry, LaunchMode.Open, Inputs()).Value;
        var resume = ArgvBuilder.Build(entry, LaunchMode.Resume, Inputs()).Value;

        _ = Assert.Single(open, a => string.Equals(a, flag, StringComparison.Ordinal));
        Assert.Contains(flag, resume, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Forms_add_arguments_only_when_unattended()
    {
        var human = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs()).Value;
        var step = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs(Model("opus"))).Value;

        Assert.Equal([.. human.SkipLast(1), "--model", "opus", "--dangerously-skip-permissions"], step, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Only_a_Step_resume_gets_form_arguments_and_a_Plan_Step_keeps_its_mode()
    {
        var step = new StepArgs("opus", new StepPolicy([], StepPermissionMode.Plan, WritablePath: null), _ref);
        var resumed = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Resume, Inputs(step, Settings)).Value;
        var plainResume = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Resume, Inputs()).Value;
        var human = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs()).Value;
        var attach = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Attach, Inputs(step, Settings));

        Assert.Contains("--model", resumed, StringComparer.Ordinal);
        Assert.Contains(Settings, resumed, StringComparer.Ordinal);
        Assert.DoesNotContain("--dangerously-skip-permissions", resumed, StringComparer.Ordinal);   // a Plan Step keeps its mode, on resume too
        Assert.Contains("--dangerously-skip-permissions", plainResume, StringComparer.Ordinal);
        Assert.DoesNotContain("--model", human, StringComparer.Ordinal);
        Assert.Equal("SND-REQ-001", attach.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Form_arguments_follow_the_expanded_open_template()
    {
        var argv = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs(new StepArgs("gpt-x", new StepPolicy([], StepPermissionMode.Plan, WritablePath: null), _ref))).Value;

        Assert.Equal(["codex", "-C", "/work/repo", ArgvBuilder.Seed(A.FirstItemId), "-m", "gpt-x", "-c", "sandbox_mode=\"read-only\""], argv, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_model_flag_twice_the_last_one_wins()
    {
        var entry = AgentEntries.ClaudeCode with { Open = ["{bin}", "--session-id", "{sessionId}", "-n", "{name}", "--model", "opus", "{seed}"] };

        var argv = ArgvBuilder.Build(entry, LaunchMode.Open, Inputs(Model("sonnet"))).Value;

        Assert.Equal(["--model", "opus"], argv.Skip(5).Take(2), StringComparer.Ordinal);
        Assert.Equal(["--model", "sonnet"], argv.Skip(argv.ToList().LastIndexOf("--model")).Take(2), StringComparer.Ordinal);
        Assert.Equal(2, argv.Count(static a => a == "--model"));
    }

    [Fact, Trait("Lane", "unit")]
    public void Claude_policy_adds_the_settings_file_the_launcher_wrote()
    {
        var argv = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs(Policy(StepPermissionMode.ReadOnly), Settings)).Value;

        Assert.Equal(["--settings", Settings], argv.TakeLast(2), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Claude_policy_without_a_settings_path_is_refused()
    {
        var argv = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs(Policy(StepPermissionMode.Plan)));

        Assert.Equal("SND-REQ-001", argv.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Codex_plan_policy_is_a_read_only_sandbox()
    {
        var argv = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs(Policy(StepPermissionMode.Plan))).Value;

        Assert.Equal(["-c", "sandbox_mode=\"read-only\""], argv.TakeLast(2), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Codex_read_only_allows_only_the_one_writable_path_and_default_changes_nothing()
    {
        var readOnly = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs(Policy(StepPermissionMode.ReadOnly, "/w/\"odd\\dir"))).Value;
        var noWrite = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs(Policy(StepPermissionMode.ReadOnly, writable: null))).Value;
        var plain = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs()).Value;
        var standard = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs(Policy(StepPermissionMode.Default))).Value;

        Assert.Equal(["-c", "sandbox_mode=\"workspace-write\"", "-c", "sandbox_workspace_write.writable_roots=[\"/w/\\\"odd\\\\dir\"]"], readOnly.TakeLast(4), StringComparer.Ordinal);
        Assert.Equal(["-c", "sandbox_mode=\"read-only\""], noWrite.TakeLast(2), StringComparer.Ordinal);
        Assert.Equal(plain, standard, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Requested_model_on_form_none_is_SND_LAUNCH_013()
    {
        var argv = ArgvBuilder.Build(AgentEntries.Aider, LaunchMode.Open, Inputs(Model("opus")));

        Assert.Equal("SND-LAUNCH-013", argv.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Requested_policy_on_form_none_is_SND_LAUNCH_013_and_nothing_starts()
    {
        var argv = ArgvBuilder.Build(AgentEntries.Aider, LaunchMode.Open, Inputs(Policy(StepPermissionMode.Plan)));

        Assert.True(argv.IsError);
        Assert.Equal("SND-LAUNCH-013", argv.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_cursor_policy_form_needs_the_worktree_and_refuses_a_relative_one()
    {
        var step = Policy(StepPermissionMode.Plan);

        Assert.Equal("SND-REQ-001", StepForms.Arguments(AgentEntries.Cursor, step, policyFilePath: null, workDir: null).Error.Code);
        Assert.Equal("SND-REQ-001", StepForms.Arguments(AgentEntries.Cursor, step, policyFilePath: null, workDir: "work/repo").Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("--dangerously-skip-permissions")]
    public void A_model_id_that_is_empty_or_starts_with_a_dash_is_refused(string model) =>
        Assert.Equal("SND-REQ-001", ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs(Model(model))).Error.Code);

    [Fact, Trait("Lane", "unit")]
    public void A_relative_writable_path_is_refused() =>
        Assert.Equal("SND-REQ-001", ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs(Policy(StepPermissionMode.ReadOnly, "relative/dir"))).Error.Code);

    [Fact, Trait("Lane", "unit")]
    public void A_step_that_asks_for_neither_adds_nothing()
    {
        var human = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs()).Value;
        var step = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Open, Inputs(new StepArgs(Model: null, Policy: null, _ref))).Value;

        Assert.Equal(human, step, StringComparer.Ordinal);
    }
}
