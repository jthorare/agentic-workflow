using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Execution;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch.Forms;

/// <summary>The 0600 settings file the launcher renders from the target-neutral StepPolicy for Claude Code.</summary>
public sealed class StepPolicyFileTests : IDisposable
{
    private static readonly LaunchId _launch = LaunchId.For(Guid.Empty);

    private readonly string _directory = Path.Combine(Directory.CreateTempSubdirectory("aw-policy").FullName, "policy");

    public void Dispose() => Directory.Delete(Path.GetDirectoryName(_directory)!, recursive: true);

    public static TheoryData<string, StepPermissionMode> Modes => new()
    {
        { "read-only", StepPermissionMode.ReadOnly },
        { "plan", StepPermissionMode.Plan },
        { "default", StepPermissionMode.Default },
    };

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(Modes))]
    public void Settings_equal_their_golden(string name, StepPermissionMode mode)
    {
        var text = Encoding.UTF8.GetString(StepPolicyFile.Render(new StepPolicy(["Read", "Grep"], mode, "/work/repo/.claude/worktrees/sindri-1")));

        Golden.Match(text, typeof(StepPolicyFileTests).Assembly, $"Launch/Golden/policy/claude-settings-{name}.json", Normalization.None);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_denied_tool_is_a_bare_name_in_the_deny_list_also_in_a_sandboxed_bypass_session()
    {
        var policy = new StepPolicy(["Read"], StepPermissionMode.Default, "/work/wt", DeniedPaths: ["/work/other"]) { DeniedTools = ["AskUserQuestion"] };

        var plain = JsonNode.Parse(StepPolicyFile.Render(policy))!["permissions"]!;
        var sandboxed = JsonNode.Parse(StepPolicyFile.Render(policy, new SandboxPolicyOverlay(new InnerPolicy(InnerMode.Refuse, []), InnerSandboxOn: false)))!["permissions"]!;

        Assert.Contains("AskUserQuestion", plain["deny"]!.AsArray().Select(static d => d!.GetValue<string>()), StringComparer.Ordinal);   // a bare name takes the tool out of the session
        Assert.Contains("Read(//work/other/**)", plain["deny"]!.AsArray().Select(static d => d!.GetValue<string>()), StringComparer.Ordinal);
        Assert.Equal("bypassPermissions", sandboxed["defaultMode"]!.GetValue<string>());
        Assert.Contains("AskUserQuestion", sandboxed["deny"]!.AsArray().Select(static d => d!.GetValue<string>()), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_policy_that_denies_no_tool_names_no_tool_in_its_deny_list()
    {
        var text = Encoding.UTF8.GetString(StepPolicyFile.Render(new StepPolicy(["Read"], StepPermissionMode.Default, "/work/wt", DeniedPaths: ["/work/other"])));

        Assert.DoesNotContain("AskUserQuestion", text, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(false)]
    [InlineData(true)]
    public void Only_a_step_agent_that_a_person_brought_back_reads_the_columns_brief(bool resumed)
    {
        var policy = new StepPolicy(["Read"], StepPermissionMode.Default, "/work/wt") { TurnMarkers = true, ResumeHook = resumed };

        Assert.Equal(resumed, Encoding.UTF8.GetString(StepPolicyFile.Render(policy)).Contains(LaunchFiles.BriefSuffix, StringComparison.Ordinal));
    }

    [Fact, Trait("Lane", "integration")]
    public void A_cards_own_agent_reads_the_columns_brief() =>
        Assert.Contains("$AW_SINDRI_LAUNCH" + LaunchFiles.BriefSuffix, File.ReadAllText(StepPolicyFile.WritePersons(_directory, _launch)), StringComparison.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void The_stop_hook_touches_the_turn_file_and_a_new_prompt_deletes_it()
    {
        var text = Encoding.UTF8.GetString(StepPolicyFile.Render(new StepPolicy(["Read"], StepPermissionMode.Default, "/work/wt")));

        Assert.Contains("\"Stop\"", text, StringComparison.Ordinal);
        Assert.Contains("touch \\\"$AW_SINDRI_HOME/launches/$AW_SINDRI_LAUNCH.turn-ended\\\"", text, StringComparison.Ordinal);
        Assert.Contains("\"UserPromptSubmit\"", text, StringComparison.Ordinal);
        Assert.Contains("\"PreToolUse\"", text, StringComparison.Ordinal);   // an agent woken without a prompt is working again
        Assert.Contains("rm -f \\\"$AW_SINDRI_HOME/launches/$AW_SINDRI_LAUNCH.turn-ended\\\"", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_API_error_stop_touches_the_turn_failed_file_and_a_new_prompt_deletes_it()
    {
        var text = Encoding.UTF8.GetString(StepPolicyFile.Render(new StepPolicy(["Read"], StepPermissionMode.Default, "/work/wt")));

        Assert.Contains("\"StopFailure\"", text, StringComparison.Ordinal);
        Assert.Contains("touch \\\"$AW_SINDRI_HOME/launches/$AW_SINDRI_LAUNCH.turn-failed\\\"", text, StringComparison.Ordinal);
        Assert.Contains("rm -f \\\"$AW_SINDRI_HOME/launches/$AW_SINDRI_LAUNCH.turn-failed\\\"", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_tool_call_in_flight_is_marked_until_it_returns_or_fails()
    {
        var text = Encoding.UTF8.GetString(StepPolicyFile.Render(new StepPolicy(["Read"], StepPermissionMode.Default, "/work/wt")));

        Assert.Contains("touch \\\"$AW_SINDRI_HOME/launches/$AW_SINDRI_LAUNCH.tool-running\\\"", text, StringComparison.Ordinal);
        Assert.Contains("\"PostToolUse\"", text, StringComparison.Ordinal);
        Assert.Contains("\"PostToolUseFailure\"", text, StringComparison.Ordinal);
        Assert.Contains("rm -f \\\"$AW_SINDRI_HOME/launches/$AW_SINDRI_LAUNCH.tool-running\\\"", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Without_a_writable_path_no_write_rule_is_added()
    {
        var text = Encoding.UTF8.GetString(StepPolicyFile.Render(new StepPolicy(["Read"], StepPermissionMode.ReadOnly, WritablePath: null)));

        Assert.DoesNotContain("Edit(", text, StringComparison.Ordinal);
        Assert.DoesNotContain("additionalDirectories", text, StringComparison.Ordinal);
        Assert.Contains("\"defaultMode\": \"plan\"", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Denied_paths_become_read_and_edit_deny_rules()
    {
        var text = Encoding.UTF8.GetString(StepPolicyFile.Render(new StepPolicy(["Read"], StepPermissionMode.Default, "/work/wt", ["/work/other", "/work/holdout"])));

        Assert.Contains("\"deny\"", text, StringComparison.Ordinal);
        foreach (var path in new[] { "other", "holdout" })
        {
            Assert.Contains($"\"Read(//work/{path}/**)\"", text, StringComparison.Ordinal);
            Assert.Contains($"\"Edit(//work/{path}/**)\"", text, StringComparison.Ordinal);
        }
    }

    [Fact, Trait("Lane", "unit")]
    public void Without_denied_paths_there_is_no_deny_key()
    {
        var text = Encoding.UTF8.GetString(StepPolicyFile.Render(new StepPolicy(["Read"], StepPermissionMode.Default, "/work/wt")));

        Assert.DoesNotContain("deny", text, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "integration")]
    public void The_file_is_written_0600_in_a_0700_directory_and_deleted_with_the_launch()
    {
        var path = StepPolicyFile.Write(_directory, _launch, new StepPolicy([], StepPermissionMode.Plan, WritablePath: null));

        Assert.Equal(StepPolicyFile.PathFor(_directory, _launch), path);
        if (!OperatingSystem.IsWindows())
        {
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(path));
            Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute, File.GetUnixFileMode(_directory));
        }

        StepPolicyFile.Delete(_directory, _launch);
        StepPolicyFile.Delete(_directory, _launch);

        Assert.False(File.Exists(path));
    }
}
