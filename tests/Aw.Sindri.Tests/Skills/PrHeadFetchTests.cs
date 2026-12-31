using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Skills;
using Aw.Sindri.Infrastructure.Launch;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Skills;
using Aw.Sindri.Tests.Workflow.Effects;

namespace Aw.Sindri.Tests.Skills;

/// <summary>The host fetches a skill Step's PR head into the run's own refs before the launch (skill flows spec §3.1), from a local origin that carries 'refs/pull/7/head'.</summary>
[Lane(TestLane.Integration)]
public sealed class PrHeadFetchTests : IAsyncLifetime
{
    private static readonly InstanceAddress _instance = InstanceAddress.From("ITM-00000000000000000000000000000001/review/1");
    private TempGitRepo _origin = null!;
    private TempGitRepo _work = null!;
    private string _prSha = string.Empty;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public async ValueTask InitializeAsync()
    {
        _origin = await TempGitRepo.Create();
        _ = await _origin.Git("checkout", "-q", "-b", "feature");
        _ = await _origin.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "the PR's change");
        _prSha = await _origin.Git("rev-parse", "HEAD");
        _ = await _origin.Git("update-ref", "refs/pull/7/head", _prSha);
        _ = await _origin.Git("checkout", "-q", "main");
        _work = await TempGitRepo.Create();
        _ = await _work.Git("remote", "add", "origin", _origin.Path);
    }

    public ValueTask DisposeAsync()
    {
        _origin.Dispose();
        _work.Dispose();
        return ValueTask.CompletedTask;
    }

    private LaunchRequest Request(string? pr) =>
        A.LaunchRequest().Unattended(new StepArgs(Model: null, Policy: null, new StepRef("review", "agent"))).OnInstance(_instance, RunToken.For(1, 1)).Build() with
        {
            RepoPath = _work.Path,
            Skill = pr is null ? null : new SkillLaunch("review", SkillTarget.ClaudeCode, SkillFixtures.Review, new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = pr }),
        };

    [Fact]
    public async Task The_PR_head_lands_on_a_branch_of_the_runs_namespace()
    {
        var fetched = await PrHeadFetch.For(Request("7"), Token);

        Assert.True(fetched.IsSuccess);
        Assert.Equal(_prSha, fetched.Value!.Head);
        Assert.Equal(_prSha, await _work.Git("rev-parse", "refs/heads/" + fetched.Value.Branch));
        Assert.Matches("^sindri/.+/1/pr$", fetched.Value.Branch);
    }

    private Task ConfigureApiOrigin() => ServeAs(_work, _origin, "api");

    // Keep the real SSH repository identity but serve its refs locally, without any network access.
    private static async Task ServeAs(TempGitRepo work, TempGitRepo origin, string name)
    {
        _ = await work.Git("config", "protocol.https.allow", "never");
        _ = await work.Git("config", "ssh.variant", "ssh");
        _ = await work.Git("config", "core.sshCommand", "sh -c 'git upload-pack \"$0\"' '" + origin.Path.Replace("'", "'\\''", StringComparison.Ordinal) + "'");
        _ = await work.Git("remote", "set-url", "origin", "ssh://git@GitHub.com/acme/" + name + ".git");
    }

    [Theory]
    [InlineData("api", "web")]
    [InlineData("web", "api")]
    public async Task Two_repositories_with_the_same_PR_number_each_fetch_only_their_own(string repo, string other)
    {
        using var origin = await TempGitRepo.Create();
        _ = await origin.Git("-c", "user.email=test@example.invalid", "-c", "user.name=test", "commit", "-q", "--allow-empty", "-m", "the " + repo + " change");
        var sha = await origin.Git("rev-parse", "HEAD");
        _ = await origin.Git("update-ref", "refs/pull/27569/head", sha);
        // The other repository's origin carries the same number at a different commit.
        _ = await _origin.Git("update-ref", "refs/pull/27569/head", _prSha);
        await ServeAs(_work, origin, repo);

        var wrong = await PrHeadFetch.For(Request("https://github.com/acme/" + other + "/pull/27569"), Token);

        Assert.True(wrong.IsError);
        Assert.Contains("acme/" + other, wrong.Error.Message, StringComparison.Ordinal);
        Assert.Empty(await _work.Git("for-each-ref", "refs/heads/sindri"));

        var own = await PrHeadFetch.For(Request("https://github.com/acme/" + repo + "/pull/27569"), Token);

        Assert.Equal(sha, own.Value!.Head);
        Assert.NotEqual(_prSha, own.Value.Head, StringComparer.Ordinal);
    }

    [Theory]
    [InlineData("https://github.com/acme/web/pull/7")]
    [InlineData("another/api#7")]
    public async Task A_different_repositorys_PR_cannot_fetch_the_same_number_from_origin(string input)
    {
        await ConfigureApiOrigin();

        var fetched = await PrHeadFetch.For(Request(input), Token);

        Assert.True(fetched.IsError);
        Assert.Empty(await _work.Git("for-each-ref", "refs/heads/sindri"));
    }

    [Fact]
    public async Task A_qualified_PR_requires_an_identifiable_origin()
    {
        var fetched = await PrHeadFetch.For(Request("acme/api#7"), Token);

        Assert.True(fetched.IsError);
        Assert.Empty(await _work.Git("for-each-ref", "refs/heads/sindri"));
    }

    [Fact]
    public async Task A_PR_link_is_fetched_like_its_number()
    {
        await ConfigureApiOrigin();
        var fetched = await PrHeadFetch.For(Request("https://github.com/acme/api/pull/7"), Token);

        Assert.Equal(_prSha, fetched.Value!.Head);
    }

    [Fact]
    public async Task A_PR_that_origin_lacks_fails_the_Step_with_gits_words_and_no_branch()
    {
        var fetched = await PrHeadFetch.For(Request("8"), Token);

        Assert.True(fetched.IsError);
        Assert.Equal(SindriErrors.SkillPrFetchFailed.Code, fetched.Error.Code);
        Assert.Contains("refs/pull/8/head", fetched.Error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task An_input_that_is_not_a_PR_fails_before_any_git_runs()
    {
        var fetched = await PrHeadFetch.For(Request("not-a-pr"), Token);

        Assert.Equal(SindriErrors.SkillPrInputInvalid.Code, fetched.Error.Code);
    }

    [Fact]
    public async Task A_launch_with_no_skill_or_no_pr_input_fetches_nothing()
    {
        Assert.Null((await PrHeadFetch.For(Request(pr: null), Token)).Value);
        var other = Request("7") with { Skill = new SkillLaunch("officeHours", SkillTarget.ClaudeCode, SkillFixtures.OfficeHours, new Dictionary<string, string>(StringComparer.Ordinal) { ["idea"] = "x" }) };
        Assert.Null((await PrHeadFetch.For(other, Token)).Value);
    }

    [Fact]
    public async Task A_graph_run_skill_node_fetches_the_PR_head_resolves_unique_branch_and_starts_worktree_at_PR_commit()
    {
        await ConfigureApiOrigin();
        var node = NodeRunAddress.Of(WorkflowRunId.Of(WorkflowSlug.From("champion"), 3, 1), NodeId.From("champion"));
        var worktree = Path.Combine(_work.Path, ".claude", "worktrees", "wf-champion-pr7");
        var siblingWorktree = Path.Combine(_work.Path, ".claude", "worktrees", "other-pr7");
        _ = await _work.Git("fetch", "origin", "feature:refs/heads/feature");
        _ = await _work.Git("worktree", "add", siblingWorktree, "feature");

        var request = A.LaunchRequest().Unattended(new StepArgs(Model: null, Policy: null, new StepRef("champion", "run_skill"))).Build() with
        {
            RepoPath = _work.Path,
            Worktree = worktree,
            Node = node,
            Skill = new SkillLaunch("prChampion", SkillTarget.ClaudeCode, SkillFixtures.Review with { Name = "pr-champion", Pushes = true }, new Dictionary<string, string>(StringComparer.Ordinal) { ["pr"] = "acme/api#7" }),
        };

        var fetched = await PrHeadFetch.For(request, Token);

        Assert.True(fetched.IsSuccess, fetched.IsError ? fetched.Error.Message : null);
        Assert.Equal(_prSha, fetched.Value!.Head);
        Assert.Equal(node.RefNamespace + "/pr", fetched.Value.Branch);
        Assert.Equal("feature", fetched.Value.HeadBranch);

        var ensureError = await LaunchWorktree.Ensure(LaunchWorktrees.Git(), request, Token, prStartRef: fetched.Value.Head);
        Assert.Null(ensureError);
        Assert.Equal(_prSha, await _work.Git("-C", worktree, "rev-parse", "HEAD"));
        Assert.Equal(node.WorkBranch, await _work.Git("-C", worktree, "rev-parse", "--abbrev-ref", "HEAD"));
    }

    [Fact]
    public async Task Ambiguous_origin_branches_at_the_same_PR_head_leave_HeadBranch_null()
    {
        _ = await _origin.Git("branch", "feature-copy", _prSha);

        var fetched = await PrHeadFetch.For(Request("7"), Token);

        Assert.True(fetched.IsSuccess);
        Assert.Null(fetched.Value!.HeadBranch);
    }
}
