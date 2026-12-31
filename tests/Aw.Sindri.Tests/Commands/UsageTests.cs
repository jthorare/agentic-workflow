using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Host.Catalog;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Commands;

/// <summary>'sindri help' (engine spec rev 8 §6.3): every 'workflow' verb the command table routes has its usage line.</summary>
public sealed class UsageTests
{
    [Theory, Trait("Lane", "unit")]
    [InlineData("complete")]
    public void Help_lists_every_workflow_verb(string verb) =>
        Assert.Single(Lines(), l => l.StartsWith($"sindri workflow {verb} ", StringComparison.Ordinal));

    [Fact, Trait("Lane", "unit")]
    public void Help_lists_index_connect_linear_with_the_token_pointer_a_session_uses() =>
        Assert.Contains("--token-env NAME", Assert.Single(Lines(), l => l.TrimStart().StartsWith("sindri index connect linear", StringComparison.Ordinal)), StringComparison.Ordinal);

    [Theory, Trait("Lane", "unit")]
    [InlineData("takeover")]
    [InlineData("handback")]
    public void Help_lists_the_short_form_of_takeover_and_handback(string verb) =>
        Assert.Single(Lines(), l => l.StartsWith($"sindri {verb} <run> <node> [--item <index>]", StringComparison.Ordinal));

    [Theory, Trait("Lane", "unit")]
    [InlineData("sindri repo onboard ", "never edits the profile")]
    [InlineData("sindri profile init ", "refuses when one exists")]
    [InlineData("sindri profile set ", "the edit is live at once")]
    public void Help_lists_repo_onboard_and_profile_init(string start, string says) =>
        Assert.Contains(says, Assert.Single(Lines(), l => l.StartsWith(start, StringComparison.Ordinal)), StringComparison.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void Help_describes_mcp_register_for_all_three_providers_with_the_providers_flag()
    {
        var line = Assert.Single(Lines(), l => l.StartsWith("sindri mcp register ", StringComparison.Ordinal));

        Assert.Contains("--providers claude,codex,cursor|all", line, StringComparison.Ordinal);
        Assert.Contains("Claude Code, Codex and Cursor", line, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("create")]
    [InlineData("edit")]
    [InlineData("update")]
    public void Help_lists_every_linear_project_verb(string verb) =>
        Assert.Single(Lines(), l => l.TrimStart().StartsWith($"sindri linear project {verb} ", StringComparison.Ordinal));

    [Theory, Trait("Lane", "unit")]
    [InlineData("sindri context query ")]
    [InlineData("sindri context lenses ")]
    public void Help_lines_for_the_cascade_reads_name_the_hops_flag(string start) =>
        Assert.Contains("--hops", Assert.Single(Lines(), l => l.TrimStart().StartsWith(start, StringComparison.Ordinal)), StringComparison.Ordinal);

    [Theory, Trait("Lane", "unit")]
    [InlineData("services [")]
    [InlineData("services run ")]
    [InlineData("services pause|resume ")]
    [InlineData("jobs [")]
    [InlineData("jobs show ")]
    [InlineData("jobs cancel ")]
    public void Help_lists_every_service_and_job_verb(string verb) =>
        Assert.Single(Lines(), l => l.StartsWith($"sindri {verb}", StringComparison.Ordinal));

    [Theory, Trait("Lane", "unit")]
    [InlineData(new[] { "services", "run", "heartbeat" }, true)]
    [InlineData(new[] { "services", "run", "heartbeat", "--detach" }, false)]
    [InlineData(new[] { "services" }, false)]
    [InlineData(new[] { "jobs", "show", "x" }, false)]
    [InlineData(new[] { "repo", "add", "/work/demo" }, true)]
    [InlineData(new[] { "repo", "add", "/work/demo", "--detach" }, false)]
    [InlineData(new[] { "repo", "onboard" }, true)]
    [InlineData(new[] { "repo", "onboard", "--detach" }, false)]
    [InlineData(new[] { "repo", "status", "--nudge" }, false)]
    public void Only_a_following_run_takes_a_second_ctrl_c(string[] args, bool follows) => Assert.Equal(follows, Interrupt.FollowsJob(args));

    [Fact, Trait("Lane", "unit")]
    public void Every_verb_that_takes_detach_is_a_job_follower_and_listens_for_ctrl_c_unless_detached()
    {
        var verbs = Lines().Where(l => l.Contains("--detach", StringComparison.Ordinal))
            .Select(l => l.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).TakeWhile(w => !w.StartsWith('[') && !w.StartsWith('<')).ToArray()).ToList();

        Assert.Contains(verbs, v => v.SequenceEqual(["context", "eval", "backtest"]));   // the list is read from the help, so a new job verb can't be left out
        Assert.All(verbs, v =>
        {
            Assert.True(Interrupt.FollowsJob(v), $"'sindri {string.Join(' ', v)}' takes --detach but Interrupt.FollowsJob doesn't list it, so Ctrl-C would kill the CLI and leave the job running");
            Assert.False(Interrupt.FollowsJob([.. v, "--detach"]));
        });
    }

    [Fact, Trait("Lane", "unit")]
    public void Help_names_no_option_the_workflow_verbs_dropped() =>
        Assert.DoesNotContain(Lines(), l => l.StartsWith("sindri workflow ", StringComparison.Ordinal) && (l.Contains("--temporal", StringComparison.Ordinal) || l.Contains("--no-wait", StringComparison.Ordinal)));

    /// <summary>Output.Error exits 1 only for 'not running' and 2 for everything else, malformed input included (review run 1).</summary>
    [Theory, Trait("Lane", "unit")]
    [InlineData("complete")]
    public void Help_gives_every_workflow_verb_the_exit_codes_the_output_uses(string verb) =>
        Assert.Contains("1 not running, 2 invalid, refused or error", Assert.Single(Lines(), l => l.StartsWith($"sindri workflow {verb} ", StringComparison.Ordinal)), StringComparison.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void Usage_lists_only_the_onyx_purge_verb() =>
        Assert.Equal(["sindri onyx down --purge"], Lines().Where(static l => l.Contains("sindri onyx", StringComparison.Ordinal)).Select(static l => l[..l.IndexOf("   ", StringComparison.Ordinal)]), StringComparer.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void Help_lists_only_workflow_complete_and_not_removed_instance_takeover_or_handback()
    {
        var workflowLines = Lines().Where(static l => l.StartsWith("sindri workflow ", StringComparison.Ordinal)).ToList();

        var only = Assert.Single(workflowLines);
        Assert.StartsWith("sindri workflow complete <run> ", only, StringComparison.Ordinal);
        Assert.DoesNotContain("workflow takeover", Usage.Text, StringComparison.Ordinal);
        Assert.DoesNotContain("workflow handback", Usage.Text, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("takeover")]
    [InlineData("handback")]
    public async Task Workflow_takeover_and_handback_are_not_routed_under_workflow(string verb)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var client = new ControlPlaneClient(
            FakeControlPlaneProbe.For(new ControlEndpoint(new Uri("http://127.0.0.1:7410"), 1, 1), new Ping(1, 1)),
            SliceHarness.Json,
            CallerHeaders.For(new AgentSession(Terminal: true, Prover: false), InMemoryHumanTokenStore.WithToken(), static _ => ValueTask.FromResult((RepoName?)null)));
        var desk = new WorkflowDesk(client, TextReader.Null, static _ => Task.FromResult<Kernel.Error?>(null));

        var exit = await WorkflowCommandTable.Run([verb, "ITM-1"], new ServiceCollection().BuildServiceProvider(), new Output(stdout, stderr, SliceHarness.Json), desk, TestContext.Current.CancellationToken);

        Assert.Equal(2, exit);
        Assert.Contains("SND-CLI-001", stderr.ToString(), StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void Help_and_the_command_list_name_no_recipe_verb_and_no_unbuilt_mission_route()
    {
        var copy = new CommandCatalog().Rows.Where(static r => r.Ui == "ready").SelectMany(static r => new[] { r.Cli.Text, r.Route }).Append(Usage.Text).OfType<string>().ToList();

        Assert.NotEmpty(copy);
        Assert.All(copy, static text =>
        {
            Assert.DoesNotContain("sindri recipe", text, StringComparison.OrdinalIgnoreCase);
            Assert.DoesNotContain("/missions", text, StringComparison.OrdinalIgnoreCase);
        });
    }

    private static IEnumerable<string> Lines() => Usage.Text.Split('\n').Select(static l => l.Trim().Replace("usage: ", string.Empty, StringComparison.Ordinal));
}
