using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Testing.Connections;

namespace Aw.Sindri.Tests.PollConnections;

[Lane(TestLane.Unit)]
public sealed class PrTriggerEligibilityTests
{
    // Revision 2 of event-pr-review-comment, event-pr-conflict and event-pr-ci-failed.
    private const string Eligible = "trigger.repo == \"jthorare/agentic-workflow\" and trigger.author == \"jthorare\"";
    private const string FailedChecks = Eligible + " and trigger.conclusion == \"failure\"";

    [Theory]
    [InlineData("github.pr.comment", Eligible)]
    [InlineData("github.pr.conflict", Eligible)]
    [InlineData("github.pr.checks", FailedChecks)]
    public void Only_the_configured_repository_and_PR_author_can_start_a_run(string kind, string filter)
    {
        var connection = ConnectionSamples.Name("github", "personal");
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["repo"] = "jthorare/agentic-workflow",
            ["author"] = "jthorare",
        };
        if (kind == "github.pr.checks")
        {
            fields["conclusion"] = "failure";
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
    [InlineData("success")]
    [InlineData("pending")]
    public void Checks_must_fail_before_the_fix_runs(string conclusion)
    {
        var fields = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["repo"] = "jthorare/agentic-workflow",
            ["author"] = "jthorare",
            ["conclusion"] = conclusion,
        };
        var polled = new PolledEvent("github:27570", new EventKind("github.pr.checks"), DateTimeOffset.UnixEpoch, fields);

        Assert.False(TriggerMatch.Wants(FailedChecks, ConnectionSamples.Name("github", "personal"), polled));
    }
}
