using System.Text.Json;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Ops;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Host;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Connections;
using Aw.Sindri.Tests.Graph;
using Aw.Sindri.Tests.Library;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Tests.PollConnections;

[Lane(TestLane.Unit)]
public sealed class PrTriggerEligibilityTests
{
    private static string Ops(string slug) => File.ReadAllText(Path.Combine(LibraryValidateTests.RepoRoot(), "docs", "sindri", "workflows", "pr-event-filters", slug + ".ops.json"));

    private static string Filter(string slug, string node)
    {
        using var document = JsonDocument.Parse(Ops(slug));
        var edit = Assert.Single(document.RootElement.EnumerateArray(), static e => string.Equals(e.GetProperty("op").GetString(), "set_config", StringComparison.Ordinal));
        Assert.Equal(node, edit.GetProperty("node").GetString());
        Assert.Equal("filter", edit.GetProperty("path").GetString());
        return edit.GetProperty("value").GetString()!;
    }

    [Theory]
    [InlineData("github.pr.comment", "event-pr-review-comment", "comment")]
    [InlineData("github.pr.conflict", "event-pr-conflict", "conflict")]
    [InlineData("github.pr.checks", "event-pr-ci-failed", "checks")]
    public void Only_the_configured_repository_and_PR_author_can_start_a_run(string kind, string slug, string node)
    {
        var filter = Filter(slug, node);
        var connection = ConnectionSamples.Name("github", "personal");
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["repo"] = "jthorare/agentic-workflow",
            ["author"] = "jthorare",
        };
        if (kind == "github.pr.checks")
        {
            fields["conclusion"] = "red";
        }

        if (kind == "github.pr.comment")
        {
            fields["commenter"] = "jthorare";
        }

        var polled = new PolledEvent("github:27569", new EventKind(kind), DateTimeOffset.UnixEpoch, fields);
        Assert.True(TriggerMatch.Wants(filter, connection, polled));

        fields["repo"] = "acme/web-app";
        Assert.False(TriggerMatch.Wants(filter, connection, polled));

        fields["author"] = "other-author";
        Assert.False(TriggerMatch.Wants(filter, connection, polled));

        fields["repo"] = "jthorare/agentic-workflow";
        Assert.False(TriggerMatch.Wants(filter, connection, polled));
    }

    [Theory]
    [InlineData("open", true)]
    [InlineData("", true)]   // the read failed: unknown is not closed
    [InlineData("closed", false)]
    public void A_comment_on_a_closed_pull_request_starts_no_run(string state, bool wanted)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["repo"] = "jthorare/agentic-workflow",
            ["author"] = "jthorare",
            ["commenter"] = "jthorare",
            ["prState"] = state,
        };
        var polled = new PolledEvent("github:27571", new EventKind("github.pr.comment"), DateTimeOffset.UnixEpoch, fields);

        Assert.Equal(wanted, TriggerMatch.Wants(Filter("event-pr-review-comment", "comment"), ConnectionSamples.Name("github", "personal"), polled));
    }

    // the repo is public: a stranger's comment on the owner's pull request must not reach an agent
    [Fact]
    public void A_strangers_comment_starts_no_run()
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["repo"] = "jthorare/agentic-workflow",
            ["author"] = "jthorare",
            ["commenter"] = "other-author",
        };
        var polled = new PolledEvent("github:27572", new EventKind("github.pr.comment"), DateTimeOffset.UnixEpoch, fields);

        Assert.False(TriggerMatch.Wants(Filter("event-pr-review-comment", "comment"), ConnectionSamples.Name("github", "personal"), polled));
    }

    // The event comes from the real poller, so the filter can't ask for a word it never sends (#5974).
    [Theory]
    [InlineData("failure", true)]
    [InlineData("timed_out", true)]
    [InlineData("success", false)]
    public async Task A_pull_request_starts_the_fix_only_when_its_checks_end_red(string checkRun, bool wanted)
    {
        var kind = new EventKind("github.pr.checks");
        var provider = new FakeProvider();
        provider.SetGitHubOpenPulls(GitHubFeedFixtures.OpenPull("acme/app", 42, "abc123", "2026-11-08T10:00:00Z"));
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "in_progress", null, null)));
        using var harness = PollerHarness.For("github", provider);
        var running = await harness.Poller.Poll(harness.Connection, kind, cursor: null, TestContext.Current.CancellationToken);
        provider.SetGitHubCheckRuns("abc123", GitHubFeedFixtures.CheckRuns(("build", "completed", checkRun, "2026-11-08T10:02:00Z")));
        var ended = await harness.Poller.Poll(harness.Connection, kind, running.Value.NextCursor, TestContext.Current.CancellationToken);

        var polled = Assert.Single(ended.Value.Events);
        var ours = polled with { Fields = new Dictionary<string, string>(polled.Fields, StringComparer.Ordinal) { ["repo"] = "jthorare/agentic-workflow", ["author"] = "jthorare" } };
        Assert.Equal(wanted, TriggerMatch.Wants(Filter("event-pr-ci-failed", "checks"), ConnectionSamples.Name("github", "personal"), ours));
    }

    // An agent starts only when the card has none (#5979): the trigger no longer reaches the fix step by itself.
    [Theory]
    [InlineData("event-pr-ci-failed", "checks")]
    [InlineData("event-pr-conflict", "conflict")]
    public void A_pull_request_event_reaches_the_fix_step_only_through_the_cards_agent(string slug, string trigger)
    {
        var ops = GraphOpJson.Parse(Ops(slug)).Value;

        var added = Assert.Single(ops.OfType<AddNodeOp>());
        Assert.Equal(BoardCardWakeBlock.TypeName, added.Type);
        Assert.Contains(new DisconnectOp(NodeId.From(trigger), NodeId.From("fix")), ops);
        Assert.Contains(new ConnectOp(NodeId.From(trigger), added.Id), ops);
        Assert.Contains(new ConnectOp(added.Id, NodeId.From("fix"), BoardCardWakeBlock.Name(BoardWakeBranch.Start)), ops);
    }

    // a comment starts no new agent: the installed shape, with the file's ops on it, is a valid graph that only wakes the card's agent
    [Fact]
    public async Task The_comment_workflow_only_wakes_the_cards_agent()
    {
        var ops = GraphOpJson.Parse(Ops("event-pr-review-comment")).Value;
        var services = Composition.Compose(new ServiceCollection(), static _ => null, new FakeTimeProvider());
        await using var provider = services.BuildServiceProvider();
        var installed = GraphFixtures.Spec(
            [
                new GraphNode(NodeId.From("comment"), "connection_event", "New PR review comment", new JsonObject { ["connection"] = "github:personal", ["event"] = "github.pr.comment" }),
                new GraphNode(NodeId.From("address"), "run_skill", "Address review comment", new JsonObject { ["skill"] = "address-review", ["repo"] = "agentic-workflow", ["inputs"] = new JsonObject { ["pr"] = "{{comment.url}}" } }),
                new GraphNode(NodeId.From("tell"), "notify", "Review comment addressed", new JsonObject { ["title"] = "Addressed", ["body"] = "{{comment.url}}" }),
                new GraphNode(NodeId.From("tell_unchanged"), "notify", "Nothing to change", new JsonObject { ["title"] = "Nothing", ["body"] = "{{comment.url}}" }),
            ],
            [GraphFixtures.Edge("comment", "address"), GraphFixtures.Edge("address", "tell", "done"), GraphFixtures.Edge("address", "tell_unchanged", "noChange")]);

        var edited = GraphOps.Apply(installed, 4, 4, ops, GraphFixtures.Validator(blocks: provider.GetRequiredService<GraphBlockRegistry>().Types));

        Assert.True(edited.IsSuccess, edited.IsError ? edited.Error.Message : null);
        Assert.Equal(["comment", "wake"], edited.Value.Nodes.Select(static n => n.Id.Value), StringComparer.Ordinal);
        var wake = edited.Value.Nodes[1];
        Assert.Equal(BoardCardWakeBlock.TypeName, wake.Type);
        var config = wake.Config.ToDictionary(static p => p.Key, static p => p.Value!.GetValue<string>(), StringComparer.Ordinal);
        Assert.Equal(
            ("comment", "comment:{{comment.deliveryId}}", "{{comment.commenter}}", "{{comment.agentReply}}"),
            (config["event"], config["eventKey"], config["commenter"], config["agentReply"]));
    }

    // the poll keeps 2000 characters of a text, so the mark at the end of a long reply is gone from 'body'
    [Theory]
    [InlineData(" <!-- sindri-agent -->", "true")]
    [InlineData(" please rename it", "false")]
    public async Task The_poll_says_from_the_whole_text_whether_an_agent_wrote_a_long_comment(string end, string agents)
    {
        var kind = new EventKind("github.pr.comment");
        var provider = new FakeProvider();
        using var harness = PollerHarness.For("github", provider);
        var before = await harness.Poller.Poll(harness.Connection, kind, cursor: null, TestContext.Current.CancellationToken);
        provider.AddGitHubEvent(GitHubFeedFixtures.ReviewComment("9001", "jthorare/agentic-workflow", 42, "jthorare", new string('a', 3000) + end, 501, inReplyTo: null, "2026-11-08T10:02:00Z"));

        var polled = await harness.Poller.Poll(harness.Connection, kind, before.Value.NextCursor, TestContext.Current.CancellationToken);

        Assert.Equal(agents, Assert.Single(polled.Value.Events).Fields["agentReply"]);
    }
}
