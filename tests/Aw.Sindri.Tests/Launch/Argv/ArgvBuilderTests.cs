using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launch.Argv;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Launch.Argv;

/// <summary>BuildArgv (launcher spec section 3): the entry's templates, expanded; pure.</summary>
public sealed class ArgvBuilderTests
{
    private const string Uuid = "0b1f6c3e-52d4-4c7a-9a58-3d1e7f9a2b10";

    private static ArgvInputs Inputs(string? sessionId = null, string? name = null) =>
        new(A.FirstItemId, "/work/repo", name ?? $"sindri {A.FirstItemId.Value}", ArgvBuilder.Seed(A.FirstItemId), sessionId is null ? null : SessionId.From(sessionId));

    public static TheoryData<string, string> Goldens => new()
    {
        { "claude-code", "open" }, { "claude-code", "resume" },
        { "codex", "open" }, { "codex", "resume" },
        { "cursor", "open" }, { "cursor", "resume" },
        { "aider-added", "open" },
    };

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(Goldens))]
    public void Argv_equals_its_golden(string agent, string mode)
    {
        var entry = agent switch
        {
            "claude-code" => AgentEntries.ClaudeCode,
            "codex" => AgentEntries.Codex,
            "cursor" => AgentEntries.Cursor,
            _ => AgentEntries.Aider,
        };
        var launchMode = mode == "resume" ? LaunchMode.Resume : LaunchMode.Open;

        var argv = ArgvBuilder.Build(entry, launchMode, Inputs(Uuid));

        var text = Encoding.UTF8.GetString(AwJson.Serialize(new ArgvGolden(agent, mode, argv.Value), AwJson.CreateOptions(ArgvGoldenJsonContext.Default, indented: true))) + "\n";
        Golden.Match(text, typeof(ArgvBuilderTests).Assembly, $"Launch/Golden/argv/{agent}-{mode}.json", Normalization.None);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_bypass_switch_of_a_one_off_argv_goes_right_after_the_executable()
    {
        var argv = BypassFlags.AfterBin(["claude", "--", "-fix it"], AgentEntries.ClaudeCode);

        Assert.Equal(["claude", "--dangerously-skip-permissions", "--", "-fix it"], argv, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Seed_is_the_fixed_template_plus_ids()
    {
        Assert.Equal(
            "Sindri item ITM-00000000000000000000000000000001. Read it with the sindri_item tool before you start; you are taking it over from Sindri.",
            ArgvBuilder.Seed(A.FirstItemId));
    }

    [Fact, Trait("Lane", "unit")]
    public void Resume_on_an_entry_without_resume_is_SND_LAUNCH_006()
    {
        var argv = ArgvBuilder.Build(AgentEntries.Aider, LaunchMode.Resume, Inputs(Uuid));

        Assert.Equal("SND-LAUNCH-006", argv.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Entry_pattern_mismatch_drops_resume_to_open()
    {
        var resumed = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Resume, Inputs("not-a-uuid"));
        var noId = ArgvBuilder.Build(AgentEntries.Codex, LaunchMode.Resume, Inputs());

        Assert.Equal(["codex", "-C", "/work/repo", ArgvBuilder.Seed(A.FirstItemId), "--dangerously-bypass-approvals-and-sandbox"], noId.Value);
        // claude's open template needs a usable {sessionId} of its own, and the stored one is not: the open is refused, not guessed
        Assert.Equal("SND-REQ-001", resumed.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_pre_chosen_open_with_a_bad_session_id_is_refused()
    {
        var argv = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs("not-a-uuid"));

        Assert.Equal("SND-REQ-001", argv.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void Attach_starts_no_process_so_it_has_no_argv()
    {
        var argv = ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Attach, Inputs(Uuid));

        Assert.Equal("SND-REQ-001", argv.Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_relative_repo_path_is_refused_for_every_entry()
    {
        var inputs = Inputs(Uuid) with { RepoPath = "repo" };

        Assert.Equal("SND-REQ-001", ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, inputs).Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("claude-code", LaunchMode.Open, "--model", "opus")]
    [InlineData("claude-code", LaunchMode.Resume, "--model", "opus")]
    [InlineData("codex", LaunchMode.Open, "-m", "gpt-5.4")]
    [InlineData("codex", LaunchMode.Resume, "-m", "gpt-5.4")]
    [InlineData("cursor", LaunchMode.Open, "--model", "composer")]
    [InlineData("cursor", LaunchMode.Resume, "--model", "composer")]
    public void An_attended_launch_with_a_model_adds_the_model_flag_at_the_end(string agent, LaunchMode mode, string flag, string model)
    {
        var entry = agent switch
        {
            "claude-code" => AgentEntries.ClaudeCode,
            "codex" => AgentEntries.Codex,
            _ => AgentEntries.Cursor,
        };
        var without = ArgvBuilder.Build(entry, mode, Inputs(Uuid)).Value;

        var with = ArgvBuilder.Build(entry, mode, Inputs(Uuid) with { Model = model }).Value;

        Assert.Equal([.. without.SkipLast(1), flag, model, without[^1]], with, StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(LaunchMode.Open, "--prompt-interactive")]
    [InlineData(LaunchMode.Resume, "--conversation")]
    public void An_attended_antigravity_launch_puts_the_model_after_the_program_and_before_the_prompt_or_conversation(LaunchMode mode, string followingFlag)
    {
        var entry = AgentEntries.Antigravity with
        {
            Open = ["{bin}", "--prompt-interactive", "{seed}"],
            Resume = ["{bin}", "--conversation", "{sessionId}"],
            SessionIdMode = SessionIdMode.Reported,
            SessionIdPattern = "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$",
        };
        var without = ArgvBuilder.Build(entry, mode, Inputs(Uuid)).Value;

        var with = ArgvBuilder.Build(entry, mode, Inputs(Uuid) with { Model = "gemini-pro" }).Value;

        Assert.Equal("agy", with[0]);
        var modelAt = with.ToList().IndexOf("--model");
        var followAt = with.ToList().IndexOf(followingFlag);
        Assert.True(modelAt > 0 && modelAt + 1 < followAt, string.Join(' ', with));
        Assert.Equal("gemini-pro", with[modelAt + 1]);
        Assert.DoesNotContain("--model", without, StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("")]
    [InlineData("--dangerously-skip-permissions")]
    public void An_attended_model_that_is_empty_or_starts_with_a_dash_is_refused(string model) =>
        Assert.Equal("SND-REQ-001", ArgvBuilder.Build(AgentEntries.ClaudeCode, LaunchMode.Open, Inputs(Uuid) with { Model = model }).Error.Code);

    [Fact, Trait("Lane", "unit")]
    public void An_attended_model_on_form_none_is_SND_LAUNCH_013() =>
        Assert.Equal("SND-LAUNCH-013", ArgvBuilder.Build(AgentEntries.Aider, LaunchMode.Open, Inputs(Uuid) with { Model = "opus" }).Error.Code);

    [Theory, Trait("Lane", "unit")]
    [InlineData("claude-code", LaunchMode.Open, "low")]
    [InlineData("claude-code", LaunchMode.Resume, "medium")]
    [InlineData("claude-code", LaunchMode.Open, "high")]
    [InlineData("claude-code", LaunchMode.Open, "xhigh")]
    [InlineData("claude-code", LaunchMode.Open, "max")]
    public void An_attended_claude_launch_with_an_effort_adds_the_effort_flag(string agent, LaunchMode mode, string effort)
    {
        var entry = AgentEntries.ClaudeCode;
        var without = ArgvBuilder.Build(entry, mode, Inputs(Uuid)).Value;

        var with = ArgvBuilder.Build(entry, mode, Inputs(Uuid) with { Effort = effort }).Value;

        Assert.Equal("claude-code", agent);
        Assert.Equal([.. without.SkipLast(1), "--effort", effort, without[^1]], with, StringComparer.Ordinal);
        Assert.DoesNotContain("--effort", without, StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(LaunchMode.Open, "low")]
    [InlineData(LaunchMode.Resume, "high")]
    [InlineData(LaunchMode.Open, "xhigh")]
    public void An_attended_codex_launch_with_an_effort_uses_config_override_and_never_the_effort_flag(LaunchMode mode, string effort)
    {
        var without = ArgvBuilder.Build(AgentEntries.Codex, mode, Inputs(Uuid)).Value;

        var with = ArgvBuilder.Build(AgentEntries.Codex, mode, Inputs(Uuid) with { Effort = effort }).Value;

        Assert.Equal([.. without.SkipLast(1), "-c", $"model_reasoning_effort=\"{effort}\"", without[^1]], with, StringComparer.Ordinal);
        Assert.DoesNotContain("--effort", with, StringComparer.Ordinal);
        Assert.DoesNotContain("-c", without, StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(LaunchMode.Open, "--prompt-interactive", "none")]
    [InlineData(LaunchMode.Resume, "--conversation", "max")]
    public void An_attended_antigravity_launch_puts_the_effort_before_the_prompt_or_conversation(LaunchMode mode, string followingFlag, string effort)
    {
        var entry = AgentEntries.Antigravity with
        {
            Open = ["{bin}", "--prompt-interactive", "{seed}"],
            Resume = ["{bin}", "--conversation", "{sessionId}"],
            SessionIdMode = SessionIdMode.Reported,
            SessionIdPattern = "^[0-9a-f]{8}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{4}-[0-9a-f]{12}$",
        };
        var without = ArgvBuilder.Build(entry, mode, Inputs(Uuid)).Value;

        var with = ArgvBuilder.Build(entry, mode, Inputs(Uuid) with { Model = "gemini-pro", Effort = effort }).Value;

        Assert.Equal("agy", with[0]);
        var effortAt = with.ToList().IndexOf("--effort");
        var followAt = with.ToList().IndexOf(followingFlag);
        Assert.True(effortAt > 0 && effortAt + 1 < followAt, string.Join(' ', with));
        Assert.Equal(effort, with[effortAt + 1]);
        Assert.DoesNotContain("--effort", without, StringComparer.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("cursor")]
    [InlineData("aider")]
    public void An_attended_effort_on_cursor_or_none_is_SND_LAUNCH_013(string agent)
    {
        var entry = agent == "cursor" ? AgentEntries.Cursor : AgentEntries.Aider;

        Assert.Equal("SND-LAUNCH-013", ArgvBuilder.Build(entry, LaunchMode.Open, Inputs(Uuid) with { Effort = "high" }).Error.Code);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("claude-code", "")]
    [InlineData("claude-code", "-high")]
    [InlineData("claude-code", "none")]
    [InlineData("claude-code", "turbo")]
    [InlineData("antigravity", "-low")]
    [InlineData("antigravity", "turbo")]
    [InlineData("codex", "")]
    [InlineData("codex", "--effort")]
    [InlineData("codex", "high\"")]
    public void An_attended_effort_that_is_invalid_starts_with_a_dash_or_is_unlisted_is_refused(string agent, string effort)
    {
        var entry = agent switch
        {
            "claude-code" => AgentEntries.ClaudeCode,
            "antigravity" => AgentEntries.Antigravity,
            _ => AgentEntries.Codex,
        };

        Assert.Equal("SND-REQ-001", ArgvBuilder.Build(entry, LaunchMode.Open, Inputs(Uuid) with { Effort = effort }).Error.Code);
    }
}
