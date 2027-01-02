using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Skills;

/// <summary>The 'pr' input of review, address-review and pr-champion (skill flows spec §3.1): a number, 'owner/repo#N' or a github.com pull request link, or SND-SKILL-006; and where the host fetches the head to.</summary>
[Lane(TestLane.Unit)]
public sealed class PrReferenceTests
{
    [Theory]
    [InlineData("7", 7)]
    [InlineData("#42", 42)]
    [InlineData(" 42 ", 42)]
    [InlineData("jthorare/agentic-workflow#5714", 5714)]
    [InlineData("<untrusted source=\"workflow:node:card\">jthorare/agentic-workflow#5714</untrusted>", 5714)]
    [InlineData("<untrusted source=\"workflow:node:card\">https://github.com/acme/api/pull/1631</untrusted>", 1631)]
    [InlineData("https://github.com/acme/api/pull/1631", 1631)]
    [InlineData("https://github.com/acme/api/pull/1631/files", 1631)]
    [InlineData("https://github.com/acme/api/pull/1631#issuecomment-9", 1631)]
    public void A_number_or_a_github_pull_link_gives_the_number(string input, int expected) => Assert.Equal(expected, PrReference.Number(input).Value);

    [Theory]
    [InlineData("")]
    [InlineData("0")]
    [InlineData("seven")]
    [InlineData("42 and 43")]
    [InlineData("https://gitlab.com/acme/api/pull/7")]
    [InlineData("https://github.com/acme/api/issues/7")]
    [InlineData("https://github.com.evil.example/acme/api/pull/7")]
    [InlineData("<untrusted source=\"workflow:node:card\">jthorare/agentic-workflow#5714</untrusted> extra")]
    [InlineData("<untrusted source=\"workflow:node:card\"><inner>5714</inner></untrusted>")]
    public void Anything_else_is_SND_SKILL_006(string input)
    {
        var parsed = PrReference.Number(input);

        Assert.True(parsed.IsError);
        Assert.Equal(SindriErrors.SkillPrInputInvalid.Code, parsed.Error.Code);
    }

    [Fact]
    public void The_head_goes_to_a_branch_of_the_runs_namespace()
    {
        var branch = PrReference.BranchOf(WorkflowInstanceId.Of(InstanceAddress.From("ITM-00000000000000000000000000000001/review/1")), runNumber: 1);

        Assert.StartsWith("sindri/", branch, StringComparison.Ordinal);
        Assert.EndsWith("/1/pr", branch, StringComparison.Ordinal);
        Assert.Equal($"+refs/pull/7/head:refs/heads/{branch}", PrReference.Refspec(7, branch));
    }

    [Fact]
    public void A_graph_node_PR_branch_lives_under_its_ref_namespace()
    {
        var node = NodeRunAddress.Of(WorkflowRunId.Of(WorkflowSlug.From("champion"), 3, 1), NodeId.From("fix"));

        Assert.Equal(node.RefNamespace + "/pr", PrReference.BranchOf(node));
    }

    [Fact]
    public void Pull_link_resolves_urls_owner_repo_shorthand_and_bare_numbers_with_repo()
    {
        Assert.Equal("https://github.com/acme/api/pull/1631", PrReference.PullLink("https://github.com/acme/api/pull/1631/files"));
        Assert.Equal("https://github.com/jthorare/agentic-workflow/pull/5714", PrReference.PullLink("jthorare/agentic-workflow#5714"));
        Assert.Equal("https://github.com/jthorare/agentic-workflow/pull/5714", PrReference.PullLink("<untrusted source=\"workflow:node:card\">jthorare/agentic-workflow#5714</untrusted>"));
        Assert.Equal("https://github.com/jthorare/agentic-workflow/pull/5714", PrReference.PullLink("#5714", "github.com", "jthorare", "agentic-workflow"));
        Assert.Null(PrReference.PullLink("5714"));
        Assert.Equal("jthorare/agentic-workflow", PrReference.OwnerRepoOf("https://github.com/jthorare/agentic-workflow/pull/5714"));
    }

    [Theory]
    [InlineData("wf/stage-in-progress-build/2-1-build/work", null, true)]
    [InlineData("fix/sandbox-egress", "main", true)]
    [InlineData("main", null, false)]
    [InlineData("MAIN", null, false)]
    [InlineData("master", null, false)]
    [InlineData("HEAD", null, false)]
    [InlineData("release/1.0", "release/1.0", false)]
    [InlineData("refs/heads/feat", null, false)]
    [InlineData("-bad", null, false)]
    [InlineData("a..b", null, false)]
    [InlineData("a b", null, false)]
    [InlineData("", null, false)]
    [InlineData(null, null, false)]
    public void IsAllowedPushTarget_permits_only_safe_non_protected_branches(string? branch, string? baseBranch, bool expected) =>
        Assert.Equal(expected, PrReference.IsAllowedPushTarget(branch, baseBranch));
}
