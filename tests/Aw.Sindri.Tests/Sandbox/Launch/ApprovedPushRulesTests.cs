using System.Text.Json;
using System.Text.RegularExpressions;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Sandbox;
using Aw.Sindri.Core.Sandbox.Plan;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Core.Workflow.Engine.Runtime;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing.Skills;
using Req = Aw.Sindri.Testing.Sandbox.SandboxRequests;

namespace Aw.Sindri.Tests.Sandbox.Launch;

/// <summary>
/// Issue 5387: the settings file Claude Code reads for a 'run_skill' node lets an approved push run 'git push origin' and the pull request commands, and keeps every other push and gh rule.
/// The commands are matched the way Claude Code documents it: deny before allow, ':*' or ' *' at the end is the command with or without arguments, and '*' elsewhere is any text.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ApprovedPushRulesTests
{
    private static readonly SandboxSettings _agentApp = new(Credentials: new SandboxCredentials(Github: GithubCredentials.AgentApp));

    private static readonly string[] _everyBashDeny =
    [
        "env", "rtk env", "printenv*", "rtk printenv*",
        "git push:*", "rtk git push:*", "*git push*", "gh:*", "rtk gh:*",
        "rm -rf /*", "rtk rm -rf /*",
        $"rm * {Req.StateDir}/locks*", $"rtk rm * {Req.StateDir}/locks*", $"mv * {Req.StateDir}/locks*", $"rtk mv * {Req.StateDir}/locks*",
        $"rm * {Req.StateDir}/judge*", $"rtk rm * {Req.StateDir}/judge*", $"mv * {Req.StateDir}/judge*", $"rtk mv * {Req.StateDir}/judge*",
    ];

    // The run_skill node's own request, planned: its policy with the fixture's worktree, and the approval the launcher copies.
    private static SandboxRequest Skill(bool pushApproved)
    {
        var skill = new SkillLaunch(SkillFixtures.BugFixOrchestrator.Name, SkillTarget.ClaudeCode, SkillFixtures.BugFixOrchestrator, new Dictionary<string, string>(StringComparer.Ordinal) { ["bug"] = "42" });
        var launch = RunSkillLaunches.RequestFor(
            NodeRunAddress.Of(WorkflowRunId.Of(WorkflowSlug.From("bug-fix"), 1, 1), NodeId.From("skill")),
            new AgentStepTarget(ItemId.From("ITM-" + new string('a', 32)), AgentId.From("claude-code"), Req.Repo),
            new RunAgentConfig("web", [], Agent: null, Prompt: string.Empty, new Dictionary<string, string>(StringComparer.Ordinal), TimeSpan.FromHours(2), [], Wall: null),
            skill,
            pushApproved);
        return Req.WriteScope with { Policy = launch.Step!.Policy! with { WritablePath = Req.Worktree }, SkillPushes = true, GithubPushApproved = launch.GithubPushApproved };
    }

    private static string[] Bash(SandboxRequest request, string effect)
    {
        var plan = SandboxPlanner.Build(SandboxMechanism.PassThrough, request).Value;
        var policy = request.Policy ?? new StepPolicy([], StepPermissionMode.Default, WritablePath: null);
        using var settings = JsonDocument.Parse(StepPolicyFile.Render(policy, SandboxPolicyOverlay.From(plan)));
        return
        [
            .. settings.RootElement.GetProperty("permissions").GetProperty(effect).EnumerateArray().Select(static r => r.GetString()!)
                .Where(static r => r.StartsWith("Bash(", StringComparison.Ordinal)).Select(static r => r["Bash(".Length..^1]),
        ];
    }

    private static bool Matches(string pattern, string command)
    {
        var prefix = pattern.EndsWith(":*", StringComparison.Ordinal) || pattern.EndsWith(" *", StringComparison.Ordinal);
        var text = Regex.Escape(prefix ? pattern[..^2] : pattern).Replace("\\*", ".*", StringComparison.Ordinal) + (prefix ? "( .*)?" : string.Empty);
        return Regex.IsMatch(command, "^" + text + "\\z", RegexOptions.CultureInvariant | RegexOptions.Singleline | RegexOptions.ExplicitCapture, TimeSpan.FromSeconds(1));
    }

    private static bool Denied(SandboxRequest request, string command) => Bash(request, "deny").Any(p => Matches(p, command));

    private static bool Listed(SandboxRequest request, string command) => Bash(request, "allow").Any(p => Matches(p, command));

    [Theory]
    [InlineData("git push origin HEAD:refs/heads/sindri/x/1/work")]
    [InlineData("rtk git push origin HEAD:refs/heads/sindri/x/1/work")]   // what the kept rtk-rewrite hook turns the line above into
    [InlineData("gh pr create --draft --title t --body-file body.md")]
    [InlineData("gh pr view 42 --json number,title")]
    [InlineData("gh pr list --head sindri/x/1/work")]
    [InlineData("gh pr diff 42")]
    [InlineData("gh pr checks 42")]
    [InlineData("gh pr comment 42 --body-file body.md")]
    [InlineData("gh repo view --json nameWithOwner")]
    public void An_approved_push_runs_the_push_and_the_pull_request_commands(string command)
    {
        var approved = Skill(pushApproved: true);

        Assert.False(Denied(approved, command), "a deny rule matches: " + command);
        Assert.True(Listed(approved, command), "no allow rule matches: " + command);
    }

    [Theory]
    [InlineData("git push --no-verify origin HEAD:main")]
    [InlineData("git push origin HEAD:main --no-veri")]   // git takes any unambiguous start of an option
    [InlineData("rtk git push origin HEAD:main --no-verify")]
    [InlineData("git -C /work/web push --no-verify origin HEAD:main")]
    [InlineData("gh pr merge 42 --squash")]
    [InlineData("gh pr review 42 --approve")]
    [InlineData("gh pr close 42")]
    [InlineData("gh pr -R o/web merge 42")]
    [InlineData("gh api repos/o/web/pulls/42/merge -X PUT")]
    [InlineData("gh api graphql -f query=mutation")]
    [InlineData("gh repo delete o/web --yes")]
    [InlineData("gh repo sync o/web")]
    [InlineData("gh release create v1")]
    [InlineData("gh secret set KEY")]
    [InlineData("gh auth token")]
    [InlineData("gh alias set m api")]
    [InlineData("gh extension install o/gh-x")]
    [InlineData("gh workflow run ci.yml")]
    [InlineData("rtk gh pr merge 42")]
    public void An_approved_push_still_denies_a_push_past_the_hook_and_every_other_GitHub_write(string command) =>
        Assert.True(Denied(Skill(pushApproved: true), command), "no deny rule matches: " + command);

    [Theory]
    [InlineData("git push https://github.com/o/other HEAD:main")]
    [InlineData("git -c core.hooksPath=/tmp/none push origin HEAD:main")]
    [InlineData("git send-pack origin HEAD:main")]
    [InlineData("gh pr ready 42")]
    public void An_approved_push_lists_no_other_push(string command) =>
        Assert.False(Listed(Skill(pushApproved: true), command), "an allow rule matches: " + command);

    [Fact]
    public void An_approved_push_lists_the_rtk_form_only_of_the_commands_the_hook_rewrites()
    {
        string[] rewritten = [.. Bash(Skill(pushApproved: true), "allow").Where(static p => p.StartsWith("rtk ", StringComparison.Ordinal)).Order(StringComparer.Ordinal)];

        Assert.Equal(["rtk git diff:*", "rtk git push origin:*", "rtk git status:*"], rewritten);
    }

    [Fact]
    public void Text_that_only_mentions_a_denied_command_is_not_denied() =>
        Assert.False(Denied(Skill(pushApproved: true), "git commit -m 'fix: a high issue in the gh api client, seen after git push'"));

    [Fact]
    public void Every_Step_without_the_approved_push_keeps_every_deny_and_lists_no_push()
    {
        SandboxRequest[] others =
        [
            Skill(pushApproved: false),
            Skill(pushApproved: true) with { SkillPushes = false },   // a trial, or a block that never pushes
            Req.WriteScope,
            Req.ReadOnly,
            Req.ReadOnly with { Settings = _agentApp },   // it can't commit, so it has nothing to push
            Req.Attended with { Settings = _agentApp },
        ];

        foreach (var request in others)
        {
            Assert.Equal(_everyBashDeny, Bash(request, "deny").Where(static p => !p.Contains("cat ", StringComparison.Ordinal)), StringComparer.Ordinal);
            Assert.DoesNotContain(Bash(request, "allow"), static p => p.Contains("push", StringComparison.Ordinal) || p.Contains("gh ", StringComparison.Ordinal));
        }
    }
}
