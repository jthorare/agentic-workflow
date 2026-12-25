using System.Text.Json;
using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Values;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Features.CodeIndexReads;
using IndexRepoHead = Aw.CodeIndex.Core.Model.RepoHead;
using RepoName = Aw.CodeIndex.Core.Values.RepoName;

namespace Aw.Sindri.Tests.CodeIndexReads;

/// <summary>The overlay on a repo's index status (code index spec §7.3): stale, building and waiting from the heads and the jobs, and the embeddings percent from the layer's own count.</summary>
public sealed class RepoHealthTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly RepoName _repo = RepoName.From("demo");
    private static readonly CommitSha _old = CommitSha.From(new string('1', 40));
    private static readonly CommitSha _new = CommitSha.From(new string('2', 40));
    private static long _next;

    private static RepoStatus Built(string embeddings = "ok", string detail = "100 of 100 embedded") => new(_repo, IndexState.Ok, _old, _now.AddMinutes(-3),
        [new LayerStatus(LayerName.Structure, LayerState.Ok, Code: null, "ok"), new LayerStatus(LayerName.Embeddings, Enum.Parse<LayerState>(embeddings, ignoreCase: true), Code: null, detail)],
        new IndexCounts(Files: 1, Symbols: 2, Edges: 3));

    private static JobRow Job(JobState state, TimeSpan endedAgo, string? outcome = null, string? code = null) => new(JobId.From("JOB-" + (++_next).ToString("x32", System.Globalization.CultureInfo.InvariantCulture)), JobKind.From("BuildCodeIndex"), JobKey.From("index:demo"), Item: null, Repo: null, Service: null, state,
        "service:code-index-main-move", _now - endedAgo - TimeSpan.FromSeconds(5), state == JobState.Running ? null : _now - endedAgo, [], Rounds: 0, Summary: null, Code: code,
        outcome is null ? null : JsonSerializer.SerializeToElement(new { outcome }), CancelledBy: null, _next);

    private static RepoHealth Of(RepoStatus status, IndexRepoHead? head, params JobRow[] jobs) => RepoHealth.Of(status, head, jobs, _now);

    [Fact, Trait("Lane", "unit")]
    public void A_current_index_is_ok_and_pending_embeddings_read_as_a_percent()
    {
        var health = Of(Built("pending", "31 of 100 embedded"), new IndexRepoHead(_repo, _old, OnDefaultBranch: true));

        Assert.Equal(("ok", 31, null), (health.State, health.EmbeddingsPercent, health.Waiting));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_head_past_the_index_is_stale()
    {
        var health = Of(Built(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true));

        Assert.Equal(("stale", 100), (health.State, health.EmbeddingsPercent));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_running_build_is_building_even_when_the_index_is_current()
    {
        var health = Of(Built(), new IndexRepoHead(_repo, _old, OnDefaultBranch: true), Job(JobState.Running, TimeSpan.Zero));

        Assert.Equal("building", health.State);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_failed_build_in_backoff_is_waiting_with_the_retry_words()
    {
        var health = Of(Built(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true), Job(JobState.Failed, TimeSpan.FromSeconds(10)));

        Assert.Equal("waiting", health.State);
        Assert.StartsWith("retrying in ", health.Waiting, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_build_a_restart_interrupted_is_no_failure_and_the_words_say_it_starts_again_gh6322()
    {
        var status = Built();
        var health = Of(status, new IndexRepoHead(_repo, _new, OnDefaultBranch: true), Job(JobState.Failed, TimeSpan.FromSeconds(10), code: "SND-JOB-001"));

        Assert.Equal(("stale", null), (health.State, health.Waiting));
        var problem = CodeIndexProblems.For(status, health);
        Assert.NotNull(problem);
        Assert.Equal(CodeIndexErrors.IndexBehind.Code, problem.Code);
        Assert.Contains("a restart interrupted its build", problem.Text, StringComparison.Ordinal);
    }

    // why: a build that takes the control plane down with it ends the same way, so a third such end in a row is a failure (issue 5680)
    [Fact, Trait("Lane", "unit")]
    public void A_third_interrupted_build_in_a_row_counts_as_a_failure_gh6322()
    {
        var health = Of(Built(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true),
            [.. Enumerable.Range(1, 3).Select(static n => Job(JobState.Failed, TimeSpan.FromSeconds(n * 10), code: "SND-JOB-001"))]);

        Assert.Equal("waiting", health.State);
        Assert.StartsWith("retrying in ", health.Waiting, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_repo_never_built_is_missing_and_has_no_percent()
    {
        var health = Of(new RepoStatus(_repo, IndexState.Missing, Commit: null, BuiltAt: null, [], Counts: null), head: null);

        Assert.Equal(("missing", null), (health.State, health.EmbeddingsPercent));
    }

    // #3342: the first build of a repo on its default branch starts on code-index-main-move's next tick, so the card can say "first build queued" without guessing.
    [Fact, Trait("Lane", "unit")]
    public void A_repo_with_no_index_and_its_head_on_the_default_branch_is_queued()
    {
        var health = Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true));

        Assert.Equal(("queued", null), (health.State, health.Waiting));
    }

    // #3181, #3187: off its default branch with no default tip no build ever starts, so the repo is unbuildable (a look with its own words), never queued or plain missing.
    [Fact, Trait("Lane", "unit")]
    public void A_repo_with_no_index_off_its_default_branch_and_no_default_tip_is_unbuildable()
        => Assert.Equal("unbuildable", Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: false)).State);

    // #3181: off its default branch the first build runs at the default branch's tip, so a repo that has one is queued like a repo on main.
    [Fact, Trait("Lane", "unit")]
    public void A_repo_with_no_index_off_its_default_branch_with_a_default_tip_is_queued()
        => Assert.Equal("queued", Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: false, DefaultTip: _old)).State);

    [Fact, Trait("Lane", "unit")]
    public void A_first_build_that_failed_inside_its_backoff_is_waiting_not_queued()
        => Assert.Equal("waiting", Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true), Job(JobState.Failed, TimeSpan.FromSeconds(10))).State);

    [Fact, Trait("Lane", "unit")]
    public void A_first_build_that_runs_is_building_not_queued()
        => Assert.Equal("building", Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true), Job(JobState.Running, TimeSpan.Zero)).State);

    // #3399: queued promises a build on code-index-main-move's next tick; while a human has it paused none starts, so the repo is missing ("needs a look").
    [Fact, Trait("Lane", "unit")]
    public void A_repo_with_no_index_on_its_default_branch_is_missing_while_code_index_main_move_is_paused()
        => Assert.Equal("missing", Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true)).Unqueued(buildServiceActive: false).State);

    [Fact, Trait("Lane", "unit")]
    public void A_repo_with_no_index_on_its_default_branch_stays_queued_while_code_index_main_move_runs()
        => Assert.Equal("queued", Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true)).Unqueued(buildServiceActive: true).State);

    // #3399: damaged wins over queued through the overlay order; this pins it, paused or not.
    [Theory, Trait("Lane", "unit")]
    [InlineData(true)]
    [InlineData(false)]
    public void A_damaged_index_on_the_default_branch_stays_damaged_not_queued(bool buildServiceActive)
        => Assert.Equal("damaged", Of(new RepoStatus(_repo, IndexState.Damaged, Commit: null, BuiltAt: null, [], Counts: null), new IndexRepoHead(_repo, _new, OnDefaultBranch: true)).Unqueued(buildServiceActive).State);

    // #3561: paused, a repo in backoff gets no retry, so it must not read as waiting; the flag lets the card name the pause and the doctor's resume.
    [Fact, Trait("Lane", "unit")]
    public void A_repo_in_backoff_is_not_waiting_to_retry_while_code_index_main_move_is_paused()
    {
        var health = Of(Built(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true), Job(JobState.Failed, TimeSpan.FromSeconds(10))).Unqueued(buildServiceActive: false);

        Assert.Equal((true, null), (health.Paused, health.Waiting));
        Assert.NotEqual("waiting", health.State, StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_repo_with_no_index_carries_the_pause_while_code_index_main_move_is_paused()
        => Assert.True(Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true)).Unqueued(buildServiceActive: false).Paused);

    [Fact, Trait("Lane", "unit")]
    public void A_stale_repo_carries_the_pause_while_code_index_main_move_is_paused()
        => Assert.True(Of(Built(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true)).Unqueued(buildServiceActive: false).Paused);

    [Fact, Trait("Lane", "unit")]
    public void A_current_index_and_a_running_build_do_not_carry_the_pause()
    {
        Assert.False(Of(Built(), new IndexRepoHead(_repo, _old, OnDefaultBranch: true)).Unqueued(buildServiceActive: false).Paused);
        Assert.False(Of(Built(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true), Job(JobState.Running, TimeSpan.Zero)).Unqueued(buildServiceActive: false).Paused);
    }

    [Fact, Trait("Lane", "unit")]
    public void No_repo_carries_the_pause_while_code_index_main_move_runs()
        => Assert.False(Of(Missing(), new IndexRepoHead(_repo, _new, OnDefaultBranch: true)).Unqueued(buildServiceActive: true).Paused);

    private static RepoStatus Missing() => new(_repo, IndexState.Missing, Commit: null, BuiltAt: null, [], Counts: null);

    [Fact, Trait("Lane", "unit")]
    public void A_detail_that_is_not_a_count_gives_no_percent() =>
        Assert.Null(Of(Built("unavailable", "SND-CODEIDX-006"), new IndexRepoHead(_repo, _old, OnDefaultBranch: true)).EmbeddingsPercent);
}
