using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Core.Worktrees;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The PR state of each listed worktree (issue 5042), from stored records only: the bound PR first, else the open PR of the repo whose head branch is the worktree's branch; a bound PR
/// that is no longer open is 'merged' or 'closed' when a record says so. A source that fails leaves the state out.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class WorktreePullStatesTests
{
    private const string Checkout = "/work/aw";

    private readonly ViewsHarness _h = new();
    private readonly FakeReviewFacts _facts = new();
    private readonly Index _index = new();

    public WorktreePullStatesTests()
    {
        var profile = new SindriProfile(1, "thor", Repos: [new RepoEntry("aw", Checkout), new RepoEntry("local", "/work/local")]);
        _h.Slice.Profiles.Live = new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml");
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static WorktreeView Tree(string name, string branch, string repo = "aw", bool tracked = true) =>
        new(tracked ? A.Worktree(name) : null, "/w/" + name, repo, branch, "git_worktree", Reclaimable: false, tracked, Dirty: false, Merged: false, Missing: false, "owner");

    private Task Bind(string name, string pr) =>
        _h.Fold(EventTypes.WorktreeTracked, new WorktreeTracked(A.Worktree(name), BoardPulls.Repo, "/w/" + name, "feat/" + name, Session: null, Card: null, pr));

    private void Open(params ReviewPull[] pulls) =>
        _ = _facts.With(new ReviewFactsSnapshot(pulls, new ProjectSourceFreshness("github", Usable: true, KnownInstants.Epoch, LastCode: null), new ReviewLibraryFacts(Reading: false, Docs: 0, WithErrors: 0, UnreadableRoots: [])));

    private async Task<string?> State(WorktreeView worktree)
    {
        var origins = new FakeRepoScanTree("/work").Checkout(Checkout, "git@github.com:JThorare/Agentic-Workflow.git");
        var states = new WorktreePullStates(_h.Views, _facts, _index, new BoardRepos(_h.Slice.Profiles, origins, _h.Slice.Clock, new DefaultBoardsSeen()));
        return (await states.States([worktree], Token)).GetValueOrDefault(worktree.Path);
    }

    [Fact]
    public async Task The_open_pr_of_the_branch_is_open_or_draft_for_a_tracked_and_an_untracked_tree()
    {
        Open(BoardPulls.Open(7), BoardPulls.Open(8) with { Draft = true });

        Assert.Equal("open", await State(Tree("a", "feat/7")));
        Assert.Equal("draft", await State(Tree("b", "feat/8", tracked: false)));
    }

    [Fact]
    public async Task A_branch_with_no_pr_an_unknown_branch_and_a_repo_with_no_origin_have_no_state()
    {
        Open(BoardPulls.Open(7), BoardPulls.Open(8) with { HeadRef = null });

        Assert.Null(await State(Tree("a", "feat/other")));
        Assert.Null(await State(Tree("a", string.Empty)));
        Assert.Null(await State(Tree("a", "feat/7", repo: "local")));
    }

    [Fact]
    public async Task The_bound_pr_wins_over_the_branch_and_reads_merged_or_closed_once_it_is_not_open()
    {
        await Bind("a", BoardPulls.Repo + "#7");
        await Bind("b", BoardPulls.Repo + "#42");
        await Bind("c", BoardPulls.Repo + "#43");
        await Bind("d", BoardPulls.Repo + "#44");
        Open(BoardPulls.Open(7) with { Draft = true, HeadRef = "renamed" }, BoardPulls.Open(8));
        _index.Answer = Results.Success<IReadOnlyDictionary<string, bool>?>(new Dictionary<string, bool>(StringComparer.Ordinal) { [BoardPulls.Repo + "#42"] = true, [BoardPulls.Repo + "#43"] = false });

        Assert.Equal("draft", await State(Tree("a", "feat/8")));
        Assert.Equal("merged", await State(Tree("b", "feat/b")));
        Assert.Equal("closed", await State(Tree("c", "feat/c")));
        Assert.Null(await State(Tree("d", "feat/d")));   // no stored record: not known, never 'closed'
    }

    [Fact]
    public async Task A_bound_pr_that_is_merged_wins_over_an_open_pr_of_the_same_branch()
    {
        await Bind("b", BoardPulls.Repo + "#42");
        Open(BoardPulls.Open(50) with { HeadRef = "feat/b" });
        _index.Answer = Results.Success<IReadOnlyDictionary<string, bool>?>(new Dictionary<string, bool>(StringComparer.Ordinal) { [BoardPulls.Repo + "#42"] = true });

        Assert.Equal("merged", await State(Tree("b", "feat/b")));
    }

    [Fact]
    public async Task A_source_that_fails_or_cannot_say_leaves_the_state_out()
    {
        await Bind("b", BoardPulls.Repo + "#42");
        Assert.Null(await State(Tree("b", "feat/b")));   // the index can't be trusted: null answer

        _index.Answer = SindriErrors.InvalidInput.With("boom");
        Assert.Null(await State(Tree("b", "feat/b")));

        _ = _facts.Failing(SindriErrors.InvalidInput.With("boom"));
        Assert.Null(await State(Tree("a", "feat/7")));
    }

    [Fact]
    public async Task A_profile_that_cannot_be_read_costs_the_branch_match_only()
    {
        await Bind("a", BoardPulls.Repo + "#7");
        Open(BoardPulls.Open(7), BoardPulls.Open(8));
        _h.Slice.Profiles.Live = SindriErrors.InvalidInput.With("boom");

        Assert.Equal("open", await State(Tree("a", "feat/a")));
        Assert.Null(await State(Tree("b", "feat/8")));
    }

    private sealed class Index : IOpenPrIndex
    {
        public Result<IReadOnlyDictionary<string, bool>?> Answer { get; set; } = Results.Success<IReadOnlyDictionary<string, bool>?>(value: null);

        public ValueTask<Result<IReadOnlyDictionary<string, bool>?>> Closed(IReadOnlyList<string> prs, CancellationToken cancellationToken) => ValueTask.FromResult(Answer);
    }
}
