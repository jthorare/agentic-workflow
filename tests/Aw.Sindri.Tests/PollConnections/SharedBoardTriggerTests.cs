using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Boards;

namespace Aw.Sindri.Tests.PollConnections;

[Lane(TestLane.Unit)]
public sealed class SharedBoardTriggerTests
{
    private static string Filter(string slug)
    {
        var trigger = Assert.Single(SharedBoardFiles.Render(slug)["nodes"]!.AsArray(), static n => n!["type"]!.GetValue<string>() == "connection_event");
        return trigger!["config"]!["filter"]!.GetValue<string>();
    }

    private static Dictionary<string, string> Fields() => new(StringComparer.Ordinal)
    {
        ["repo"] = "acme/app",
        ["author"] = "octocat",
        ["commenter"] = "octocat",
    };

    [Theory]
    [InlineData("github.pr.comment", "event-pr-review-comment")]
    [InlineData("github.pr.conflict", "event-pr-conflict")]
    [InlineData("github.pr.checks", "event-pr-ci-failed")]
    public void Only_the_boards_repository_and_author_can_start_a_run(string kind, string slug)
    {
        var filter = Filter(slug);
        var connection = ConnectionSamples.Name("github", "work");
        var fields = Fields();
        if (kind == "github.pr.checks")
        {
            fields["conclusion"] = "red";
        }

        var polled = new PolledEvent("github:27569", new EventKind(kind), DateTimeOffset.UnixEpoch, fields);
        Assert.True(TriggerMatch.Wants(filter, connection, polled));

        fields["repo"] = "acme/web";
        Assert.False(TriggerMatch.Wants(filter, connection, polled));

        fields["author"] = "someone-else";
        Assert.False(TriggerMatch.Wants(filter, connection, polled));

        fields["repo"] = "acme/app";
        Assert.False(TriggerMatch.Wants(filter, connection, polled));
    }

    [Theory]
    [InlineData("open", true)]
    [InlineData("", true)]   // the read failed: unknown is not closed
    [InlineData("closed", false)]
    public void A_comment_on_a_closed_pull_request_starts_no_run(string state, bool wanted)
    {
        var fields = Fields();
        fields["prState"] = state;
        var polled = new PolledEvent("github:27571", new EventKind("github.pr.comment"), DateTimeOffset.UnixEpoch, fields);

        Assert.Equal(wanted, TriggerMatch.Wants(Filter("event-pr-review-comment"), ConnectionSamples.Name("github", "work"), polled));
    }
}
