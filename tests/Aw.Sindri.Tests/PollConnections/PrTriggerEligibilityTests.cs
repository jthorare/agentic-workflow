using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Connections.Polling;
using Aw.Sindri.Features.PollConnections;
using Aw.Sindri.Testing.Connections;
using Aw.Sindri.Tests.Library;

namespace Aw.Sindri.Tests.PollConnections;

[Lane(TestLane.Unit)]
public sealed class PrTriggerEligibilityTests
{
    private static string Filter(string slug, string node)
    {
        var path = Path.Combine(LibraryValidateTests.RepoRoot(), "tests", "Aw.Sindri.Tests", "PollConnections", "Fixtures", slug + ".ops.json");
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        var edit = Assert.Single(document.RootElement.EnumerateArray());
        Assert.Equal("set_config", edit.GetProperty("op").GetString());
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

        Assert.False(TriggerMatch.Wants(Filter("event-pr-ci-failed", "checks"), ConnectionSamples.Name("github", "personal"), polled));
    }
}
