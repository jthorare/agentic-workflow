using System.Text.Json.Nodes;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Checks;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Graph.Blocks;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Testing.Workflow;
using Aw.Sindri.Tests.Sessions;

namespace Aw.Sindri.Tests.Boards;

/// <summary>
/// The port of 'open_draft_pr' (issue 6266) on the fake forge: where the push goes, what refuses it, and that a second call or a retry after a cut opens no second pull request.
/// The run is 'card-plan-build@9:15' and the step is 'build', so the launch's branch is 'wf/card-plan-build/9-15-build/work'.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class DraftPullPublisherTests
{
    private const string Checkout = "/co/api";
    private const string StepBranch = "wf/card-plan-build/9-15-build/work";
    private const string Remote = "sindri/crd_1";
    private static readonly string _tip = new('a', 40);
    private static readonly string _older = new('b', 40);
    private static readonly PullRepo _repo = new("github.com", "acme", "api");
    private static readonly DraftPullAsk _ask = new(WorkflowRunId.From("card-plan-build@9:15"), NodeId.From("build"), BoardCardId.From("crd_1"), "Fix the note", "What changed");

    private readonly FakePullRequests _forge = new(["github.com"]);
    private readonly Tips _tips = new();
    private readonly Scan _scan = new();
    private readonly InMemoryWorkflowRunStore _runs = new(TimeProvider.System);
    private bool _allowPush = true;

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public DraftPullPublisherTests()
    {
        _tips.Branches[(Checkout, StepBranch)] = _tip;
    }

    private DraftPullPublisher Publisher() => new(
        new Approved(new SindriProfile(1, "thor", Repos: [new RepoEntry("api", Checkout), new RepoEntry("web", "/co/web")],
            Sandbox: new SandboxSettings(Repos: new Dictionary<string, SandboxRepoSettings>(StringComparer.Ordinal) { ["api"] = new(AllowPush: _allowPush) }))),
        _tips, new Origins(), _forge, _scan, new ReplacingScrubber("hunter2", "[redacted]"), _runs);

    [Fact]
    public async Task Pushes_the_steps_own_branch_to_the_cards_branch_and_opens_one_draft()
    {
        var made = await Publisher().Publish(_ask, Token);

        Assert.Equal(new PullBranchPush(_repo, Checkout, Remote, _tip, LeaseSha: null), Assert.Single(_forge.Pushed));
        var opened = Assert.Single(_forge.Opened);
        Assert.Equal((Remote, "main", _tip, true), (opened.Head, opened.Base, opened.HeadSha, opened.Draft));
        Assert.Equal("sindri-card:crd_1", opened.Marker);
        Assert.Equal(new DraftPullMade("https://github.com/acme/api/pull/1", 1, Remote, _tip, DraftPullMade.Opened), made.Value);
        Assert.Equal<(string, string, string?)>((Checkout, _tip, null), Assert.Single(_scan.Asked));
        Assert.DoesNotContain("Merge", _forge.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_scan_that_cannot_run_refuses_the_push()
    {
        _scan.Failure = SindriErrors.ScrubPushUnreadable.With("commit aaaaaaa can't be scanned");

        var made = await Publisher().Publish(_ask, Token);

        Assert.Equal(SindriErrors.ScrubPushUnreadable.Code, made.Error.Code);
        Assert.Empty(_forge.Pushed);
        Assert.Empty(_forge.Opened);
    }

    [Fact]
    public async Task A_secret_in_an_outgoing_commit_refuses_the_push()
    {
        _scan.Failure = SindriErrors.ScrubPushedSecrets.With("refused: 1 likely secret(s)");

        var made = await Publisher().Publish(_ask, Token);

        Assert.Equal(SindriErrors.ScrubPushedSecrets.Code, made.Error.Code);
        Assert.Empty(_forge.Pushed);
    }

    [Fact]
    public async Task A_remote_tip_that_ours_does_not_contain_is_refused()
    {
        _ = _forge.Seed(new OpenPull(_repo, Remote, "main", _older, "Earlier", "Body", Draft: true, "sindri-card:crd_1"));

        var made = await Publisher().Publish(_ask, Token);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, made.Error.Code);
        Assert.Contains("never forces", made.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_forge.Pushed);
        Assert.Empty(_forge.Opened);
    }

    [Fact]
    public async Task A_newer_commit_that_contains_the_pull_requests_head_is_pushed_with_a_lease_on_it()
    {
        var seeded = _forge.Seed(new OpenPull(_repo, Remote, "main", _older, "Earlier", "Body", Draft: true, "sindri-card:crd_1"));
        _ = _tips.Ancestors.Add((_tip, _older));

        var made = await Publisher().Publish(_ask, Token);

        Assert.Equal(new PullBranchPush(_repo, Checkout, Remote, _tip, _older), Assert.Single(_forge.Pushed));
        Assert.Equal(new DraftPullMade(seeded.Link, seeded.Number, Remote, _tip, DraftPullMade.Updated), made.Value);
        Assert.Equal<(string, string, string?)>((Checkout, _tip, _older), Assert.Single(_scan.Asked));
        Assert.Empty(_forge.Opened);
    }

    [Fact]
    public async Task A_second_run_at_the_same_commit_changes_nothing()
    {
        var first = await Publisher().Publish(_ask, Token);
        var second = await Publisher().Publish(_ask, Token);

        Assert.Equal(first.Value with { Outcome = DraftPullMade.Unchanged }, second.Value);
        _ = Assert.Single(_forge.Pushed);
        _ = Assert.Single(_forge.Pulls);
    }

    [Fact]
    public async Task A_crash_between_push_and_open_gives_one_pull_request()
    {
        // The first try pushed the branch and died before the forge was asked to open anything.
        _ = await _forge.PushBranch(new PullBranchPush(_repo, Checkout, Remote, _tip, LeaseSha: null), Token);

        var retried = await Publisher().Publish(_ask, Token);
        var again = await Publisher().Publish(_ask, Token);

        Assert.Equal(DraftPullMade.Opened, retried.Value.Outcome);
        Assert.Equal(DraftPullMade.Unchanged, again.Value.Outcome);
        _ = Assert.Single(_forge.Pulls);
        _ = Assert.Single(_forge.Opened);
        Assert.Equal([null, null, _tip], _forge.Pushed.Select(static p => p.LeaseSha), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_branch_at_another_commit_with_no_pull_request_of_the_card_is_refused()
    {
        _ = await _forge.PushBranch(new PullBranchPush(_repo, Checkout, Remote, _older, LeaseSha: null), Token);

        var made = await Publisher().Publish(_ask, Token);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, made.Error.Code);
        Assert.Contains("holds another commit", made.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_forge.Opened);
    }

    [Fact]
    public async Task Without_allowPush_it_refuses_and_names_the_key()
    {
        _allowPush = false;

        var made = await Publisher().Publish(_ask, Token);

        Assert.Contains("sandbox.repos.api.allowPush", made.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_forge.Calls);
        Assert.Empty(_scan.Asked);
    }

    [Fact]
    public async Task A_step_that_left_no_branch_in_a_repo_of_the_profile_is_refused()
    {
        var made = await Publisher().Publish(_ask with { From = NodeId.From("review") }, Token);

        Assert.Contains("wf/card-plan-build/9-15-review/work", made.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_forge.Calls);
    }

    [Fact]
    public async Task A_title_that_starts_with_dashes_stays_data_and_secrets_are_redacted()
    {
        var made = await Publisher().Publish(_ask with { Title = "--force --repo=evil/x", Body = "token hunter2\n--delete main" }, Token);

        Assert.True(made.IsSuccess);
        var opened = Assert.Single(_forge.Opened);
        Assert.Equal("--force --repo=evil/x", opened.Title);
        Assert.Equal("token [redacted]\n--delete main", opened.Body);
        Assert.Equal((_repo, Remote), (opened.Repo, opened.Head));
        Assert.Equal((Remote, _tip), (_forge.Pushed[0].Branch, _forge.Pushed[0].Sha));
    }

    [Fact]
    public async Task A_long_title_is_redacted_before_it_is_cut_so_no_part_of_a_secret_is_left()
    {
        var made = await Publisher().Publish(_ask with { Title = new string('x', 196) + " hunter2" }, Token);

        Assert.True(made.IsSuccess);
        var title = Assert.Single(_forge.Opened).Title;
        Assert.Equal(OpenDraftPrBlock.MaxTitleCharacters, title.Length);
        Assert.EndsWith(" [re", title, StringComparison.Ordinal);
        Assert.DoesNotContain("hun", title, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Fix\r\n\tthe  note\u0007", "Fix the note")]
    [InlineData("--title=x\n--body-file /etc/passwd", "--title=x --body-file /etc/passwd")]
    [InlineData("Fix hunter2\nnow", "Fix [redacted] now")]
    public async Task A_title_is_redacted_first_and_made_one_line_after(string title, string sent)
    {
        _ = await Publisher().Publish(_ask with { Title = title }, Token);

        Assert.Equal(sent, Assert.Single(_forge.Opened).Title);
    }

    [Fact]
    public async Task A_run_again_from_the_publishing_step_finds_the_branch_of_the_run_that_made_the_commit()
    {
        _ = await Rerun("card-plan-build@9:16", of: "card-plan-build@9:15", fromNode: "publish");
        var third = await Rerun("card-plan-build@9:17", of: "card-plan-build@9:16", fromNode: "publish");

        var made = await Publisher().Publish(_ask with { Run = third }, Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : string.Empty);
        Assert.Equal(_tip, Assert.Single(_forge.Pushed).Sha);
    }

    [Fact]
    public async Task A_continued_run_of_the_agent_step_finds_the_branch_that_the_step_carried_on()
    {
        // 9:15 made the branch; 9:16 continued the step on it and failed; 9:17 continues it again. No run after 9:15 has a branch of its own.
        var run = await Rerun("card-plan-build@9:17", of: "card-plan-build@9:16", fromNode: "build", origin: "card-plan-build@9:15");

        var made = await Publisher().Publish(_ask with { Run = run }, Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : string.Empty);
        Assert.Equal(_tip, Assert.Single(_forge.Pushed).Sha);
    }

    [Fact]
    public async Task A_run_again_from_the_agent_step_sends_the_new_runs_own_branch()
    {
        var run = await Rerun("card-plan-build@9:16", of: "card-plan-build@9:15", fromNode: "build");
        _tips.Branches[(Checkout, "wf/card-plan-build/9-16-build/work")] = _older;

        _ = await Publisher().Publish(_ask with { Run = run }, Token);

        Assert.Equal(_older, Assert.Single(_forge.Pushed).Sha);
    }

    [Fact]
    public async Task Inside_a_for_each_the_branch_of_the_same_item_goes_out()
    {
        _tips.Branches.Clear();
        _tips.Branches[(Checkout, "wf/card-plan-build/9-15-build-2/work")] = _older;

        var made = await Publisher().Publish(_ask with { Item = 2 }, Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : string.Empty);
        Assert.Equal(_older, Assert.Single(_forge.Pushed).Sha);
    }

    [Fact]
    public async Task Inside_a_for_each_a_step_from_before_the_loop_is_still_found()
    {
        var made = await Publisher().Publish(_ask with { Item = 2 }, Token);

        Assert.True(made.IsSuccess, made.IsError ? made.Error.Message : string.Empty);
        Assert.Equal(_tip, Assert.Single(_forge.Pushed).Sha);
    }

    [Fact]
    public async Task A_step_without_a_commit_is_refused_before_the_push()
    {
        _ = _tips.OnOrigin.Add((_tip, "main"));

        var made = await Publisher().Publish(_ask, Token);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, made.Error.Code);
        Assert.Contains("made no commit", made.Error.Message, StringComparison.Ordinal);
        Assert.Empty(_forge.Pushed);
        Assert.Empty(_scan.Asked);
        Assert.Empty(_forge.Opened);
    }

    [Theory]
    [InlineData("""{"kind":"manual","payload":{"kind":"rerun","of":"card-plan-build@9:15","fromNode":"publish"}}""")]
    [InlineData("""{"kind":"manual","of":"card-plan-build@9:15","fromNode":"build","continue":{"origin":"card-plan-build@9:15"}}""")]
    public async Task A_trigger_that_sindri_did_not_write_as_a_run_again_names_no_other_runs_branch(string trigger)
    {
        // Only Sindri writes the kind at the top of a trigger. A caller's payload that looks like a run again must not choose whose branch goes out.
        var run = await Stored("card-plan-build@9:16", trigger);

        var made = await Publisher().Publish(_ask with { Run = run }, Token);

        Assert.Equal(SindriErrors.GraphBlockFailed.Code, made.Error.Code);
        Assert.Empty(_forge.Pushed);
    }

    private Task<WorkflowRunId> Rerun(string id, string of, string fromNode, string? origin = null)
    {
        var trigger = new JsonObject { ["kind"] = "rerun", ["of"] = of, ["fromNode"] = fromNode };
        if (origin is not null)
        {
            trigger["continue"] = new JsonObject { ["origin"] = origin, ["previous"] = "failed" };
        }

        return Stored(id, trigger.ToJsonString());
    }

    private async Task<WorkflowRunId> Stored(string id, string trigger)
    {
        var run = WorkflowRunId.From(id);
        var at = DateTimeOffset.UnixEpoch;
        _ = (await _runs.Insert(new WorkflowRun(run, WorkflowId.From("WF-" + new string('0', 32)), 9, trigger, WorkflowRunStatus.Running, Outputs: null, Error: null, ItemId: null, at, EndedAt: null), Token)).Value;
        return run;
    }

    private sealed class Approved(SindriProfile profile) : IApprovedProfile
    {
        public ValueTask<Result<LoadedProfile?>> Latest(CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<LoadedProfile?>(new LoadedProfile(profile, ProfileHash.From(new string('b', 64)), "/home/profile.yaml")));
    }

    private sealed class Origins : IForgeRepos
    {
        public ValueTask<Result<PullRepo>> OfWorkspace(string workspace, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(_repo));
    }

    private sealed class Tips : IBranchTips
    {
        public Dictionary<(string Checkout, string Branch), string> Branches { get; } = [];

        public HashSet<(string Tip, string Ancestor)> Ancestors { get; } = [];

        public ValueTask<string?> Tip(string checkout, string branch, CancellationToken cancellationToken) => ValueTask.FromResult(Branches.GetValueOrDefault((checkout, branch)));

        public HashSet<(string Sha, string Branch)> OnOrigin { get; } = [];

        public ValueTask<bool> Contains(string checkout, string tip, string ancestor, CancellationToken cancellationToken) => ValueTask.FromResult(Ancestors.Contains((tip, ancestor)));

        public ValueTask<bool> OnRemoteBranch(string checkout, string sha, string branch, CancellationToken cancellationToken) => ValueTask.FromResult(OnOrigin.Contains((sha, branch)));
    }

    private sealed class Scan : IPushScan
    {
        public Error? Failure { get; set; }

        public List<(string Checkout, string Sha, string? RemoteSha)> Asked { get; } = [];

        public ValueTask<Result<Unit>> Outgoing(string checkout, string sha, string? remoteSha, CancellationToken cancellationToken)
        {
            Asked.Add((checkout, sha, remoteSha));
            return ValueTask.FromResult(Failure is { } failure ? Results.Failure<Unit>(failure) : Results.Ok());
        }
    }
}
