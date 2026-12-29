using Aw.CodeIndex.Core;
using Aw.CodeIndex.Core.Embedding;
using Aw.CodeIndex.Core.Facade;
using Aw.CodeIndex.Core.Model;
using Aw.CodeIndex.Core.Ports;
using Aw.CodeIndex.Core.Values;
using Aw.CodeIndex.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Core.Jobs;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.CodeIndexJobs;
using Aw.Sindri.Tests.Server;
using IndexRepoHead = Aw.CodeIndex.Core.Model.RepoHead;
using JobId = Aw.Sindri.Core.Ids.JobId;
using JobKey = Aw.Sindri.Core.Ids.JobKey;
using JobKind = Aw.Sindri.Core.Ids.JobKind;
using RepoStatus = Aw.CodeIndex.Core.Facade.RepoStatus;

namespace Aw.Sindri.Tests.CodeIndexJobs;

/// <summary>The code index's doctor rows (code index spec §8): the words keyed by the §7.3 state.</summary>
public sealed class CodeIndexDoctorTests
{
    private static readonly DateTimeOffset _now = new(2026, 10, 22, 12, 0, 0, TimeSpan.Zero);
    private static readonly RepoName _repo = RepoName.From("demo");
    private static readonly CommitSha _old = CommitSha.From(new string('1', 40));
    private static readonly CommitSha _new = CommitSha.From(new string('2', 40));

    private static LayerStatus Ok(LayerName layer) => new(layer, LayerState.Ok, Code: null, "ok");

    private static RepoStatus Built(params LayerStatus[] layers) => new(_repo, IndexState.Ok, _old, _now.AddMinutes(-3), layers, new IndexCounts(Files: 1, Symbols: 2, Edges: 3));

    private static DoctorCheck RepoRow(RepoStatus status, IndexRepoHead? head = null) =>
        CodeIndexDoctor.Rows(new([status], head is null ? [] : [head], []), _now).Single(static c => c.Name == "code-index:demo");

    [Fact, Trait("Lane", "unit")]
    public void A_stale_index_whose_build_a_restart_interrupted_says_it_starts_again_gh6322()
    {
        var interrupted = new JobRow(JobId.From("JOB-00000000000000000000000000000001"), JobKind.From("BuildCodeIndex"), JobKey.From("index:demo"), Item: null, Repo: null, Service: null, JobState.Failed,
            "service:code-index-main-move", _now.AddSeconds(-15), _now.AddSeconds(-10), [], Rounds: 0, Summary: null, Code: "SND-JOB-001", Result: null, CancelledBy: null, Sequence: 1);

        var row = CodeIndexDoctor.Rows(new([Built(Ok(LayerName.Structure))], [new IndexRepoHead(_repo, _new, OnDefaultBranch: true)], [interrupted]), _now).Single(static c => c.Name == "code-index:demo");

        Assert.Contains("a restart interrupted the build; it starts again", row.Detail, StringComparison.Ordinal);
        Assert.Equal("none needed: the next tick builds it", row.Fix);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_current_index_is_ok_with_its_commit_age_and_layer_words()
    {
        var row = RepoRow(Built(Ok(LayerName.Structure), Ok(LayerName.Graph), new LayerStatus(LayerName.Embeddings, LayerState.Pending, Code: null, "pending")), new IndexRepoHead(_repo, _old, OnDefaultBranch: true));

        Assert.Equal(CheckState.Ok, row.State);
        Assert.Equal("1111111, 3 min old, structure ok · graph ok · embeddings pending", row.Detail);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_current_index_with_embeddings_left_unavailable_is_a_warning_that_names_the_code_gh_3069()
    {
        var down = new LayerStatus(LayerName.Embeddings, LayerState.Unavailable, "SND-CODEIDX-006", "8576 of 26249 embedded");
        var row = RepoRow(Built(Ok(LayerName.Structure), Ok(LayerName.Graph), down), new IndexRepoHead(_repo, _old, OnDefaultBranch: true));

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("embeddings unavailable (SND-CODEIDX-006): 8576 of 26249 embedded", row.Detail, StringComparison.Ordinal);
        Assert.NotNull(row.Fix);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_layer_unavailable_with_no_code_keeps_the_row_ok_gh_3069()
    {
        var deps = new LayerStatus(LayerName.Deps, LayerState.Unavailable, Code: null, "not built by this version");
        var row = RepoRow(Built(Ok(LayerName.Structure), deps), new IndexRepoHead(_repo, _old, OnDefaultBranch: true));

        Assert.Equal(CheckState.Ok, row.State);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_head_past_the_index_is_a_warning_that_names_both_commits()
    {
        var row = RepoRow(Built(Ok(LayerName.Structure)), new IndexRepoHead(_repo, _new, OnDefaultBranch: true));

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("stale: index at 1111111, head at 2222222", row.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_checkout_off_main_says_so()
    {
        var row = RepoRow(Built(Ok(LayerName.Structure)), new IndexRepoHead(_repo, _new, OnDefaultBranch: false));

        Assert.Equal((CheckState.Warn, "checkout is not on main; the index at 1111111 is served"), (row.State, row.Detail));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_damaged_index_fails_and_says_it_rebuilds()
    {
        var row = RepoRow(new RepoStatus(_repo, IndexState.Damaged, Commit: null, BuiltAt: null, [], Counts: null));

        Assert.Equal((CheckState.Fail, "index damaged, rebuilding (SND-CODEIDX-010)"), (row.State, row.Detail));
    }

    // #3399: while code-index-main-move is paused no build starts, so the row names the pause and the resume, never "queued".
    [Fact, Trait("Lane", "unit")]
    public void A_repo_with_no_index_while_code_index_main_move_is_paused_names_the_resume()
    {
        var row = PausedRow(new RepoStatus(_repo, IndexState.Missing, Commit: null, BuiltAt: null, [], Counts: null), new IndexRepoHead(_repo, _new, OnDefaultBranch: true));

        Assert.Equal((CheckState.Warn, "no index: code-index-main-move is paused, so no build starts", Resume), (row.State, row.Detail, row.Fix));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_stale_index_while_code_index_main_move_is_paused_names_the_resume()
    {
        var row = PausedRow(Built(Ok(LayerName.Structure)), new IndexRepoHead(_repo, _new, OnDefaultBranch: true));

        Assert.Equal((CheckState.Warn, "stale: index at 1111111, head at 2222222; code-index-main-move is paused", Resume), (row.State, row.Detail, row.Fix));
    }

    private const string Resume = "sindri services resume code-index-main-move";

    private static DoctorCheck PausedRow(RepoStatus status, IndexRepoHead head) =>
        CodeIndexDoctor.Rows(new([status], [head], [], BuildServiceActive: false), _now).Single(static c => c.Name == "code-index:demo");

    [Fact, Trait("Lane", "unit")]
    public void A_repo_with_no_index_is_a_queued_first_build()
    {
        var row = RepoRow(new RepoStatus(_repo, IndexState.Missing, Commit: null, BuiltAt: null, [], Counts: null));

        Assert.Equal((CheckState.Warn, "first build queued"), (row.State, row.Detail));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_repo_off_its_default_branch_with_no_main_or_origin_main_says_so_not_first_build_queued_gh3181()
    {
        var row = RepoRow(new RepoStatus(_repo, IndexState.Missing, Commit: null, BuiltAt: null, [], Counts: null), new IndexRepoHead(_repo, _new, OnDefaultBranch: false, DefaultTip: null));

        Assert.Equal(CheckState.Warn, row.State);
        Assert.DoesNotContain("first build queued", row.Detail, StringComparison.Ordinal);
        Assert.Contains("no main or origin/main", row.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_running_first_build_reads_as_building_even_with_no_main_or_origin_main_gh3928()
    {
        var running = new JobRow(JobId.From($"JOB-{1:x32}"), JobKind.From("BuildCodeIndex"), JobKey.From("index:demo"), Item: null, Core.Ids.RepoName.From("demo"), Service: null, JobState.Running,
            "service:code-index", _now.AddMinutes(-1), EndedAt: null, [], 0, Summary: null, Code: null, Result: null, CancelledBy: null, Sequence: 1);

        var row = CodeIndexDoctor.Rows(new([new RepoStatus(_repo, IndexState.Missing, Commit: null, BuiltAt: null, [], Counts: null)], [new IndexRepoHead(_repo, _new, OnDefaultBranch: false, DefaultTip: null)], [running]), _now)
            .Single(static c => c.Name == "code-index:demo");

        Assert.Equal((CheckState.Warn, "building the first index"), (row.State, row.Detail));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_repo_off_its_default_branch_with_a_default_tip_and_no_index_is_still_a_queued_first_build_gh3181()
    {
        var row = RepoRow(new RepoStatus(_repo, IndexState.Missing, Commit: null, BuiltAt: null, [], Counts: null), new IndexRepoHead(_repo, _new, OnDefaultBranch: false, DefaultTip: _old));

        Assert.Equal((CheckState.Warn, "first build queued"), (row.State, row.Detail));
    }

    [Fact, Trait("Lane", "unit")]
    public void An_unavailable_graph_is_a_warning_with_the_codes_fix_and_never_a_failure()
    {
        var rows = CodeIndexDoctor.Rows(new([Built(Ok(LayerName.Structure), new LayerStatus(LayerName.Graph, LayerState.Unavailable, "SND-CODEIDX-007", "no sandbox"))], [], []), _now);

        var graph = rows.Single(static c => c.Name == "code-index:graphify");
        Assert.Equal(CheckState.Warn, graph.State);
        Assert.Contains("bubblewrap", graph.Fix, StringComparison.Ordinal);
        Assert.DoesNotContain(rows, static c => c.State == CheckState.Fail);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_stored_pin_mismatch_on_the_embeddings_layer_warns_on_the_ollama_row()
    {
        var rows = CodeIndexDoctor.Rows(new([Built(Ok(LayerName.Structure), new LayerStatus(LayerName.Embeddings, LayerState.Unavailable, "SND-CODEIDX-009", "model digest"))], [], []), _now);

        Assert.Equal(CheckState.Warn, rows.Single(static c => c.Name == "code-index:ollama").State);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_refused_chunk_on_the_embeddings_layer_names_the_real_cause_not_start_ollama_issue_3128()
    {
        var rejected = new LayerStatus(LayerName.Embeddings, LayerState.Unavailable, CodeIndexErrors.EmbeddingInputRejected.Code, "a chunk was refused");
        var rows = CodeIndexDoctor.Rows(new([Built(Ok(LayerName.Structure), rejected)], [], []), _now);

        var fix = rows.Single(static c => c.Name == "code-index:ollama").Fix;

        Assert.Contains("too long", fix, StringComparison.Ordinal);
        Assert.DoesNotContain("start Ollama", fix, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_layer_settled_with_a_refused_chunk_shows_the_017_fix_on_the_ollama_row_issue_3128()
    {
        var status = await SettledWithOneRefused();

        var row = CodeIndexDoctor.Rows(new([status], [], []), _now).Single(static c => c.Name == "code-index:ollama");

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("too long", row.Fix, StringComparison.Ordinal);
        Assert.Contains("SND-CODEIDX-017", row.Detail, StringComparison.Ordinal);
    }

    // The status of a repo whose embeddings layer ran for real (EmbeddingsLayer over the fake store) with one text the model refused.
    private static async Task<RepoStatus> SettledWithOneRefused()
    {
        var token = TestContext.Current.CancellationToken;
        var symbol = new SymbolRecord(SymbolRef.From("demo:src/A.cs#A.Run"), "Run", "A.Run", SymbolKind.Method, 0, 1, 5, Exported: true, Utility: false, "void Run()", "shape", TokenCount: 10, Complexity: 1, MinHash: default, [], Body: "REFUSED body", []);
        var store = new FakeIndexStore();
        var begun = await store.BeginBuild(_repo, incremental: false, token);
        await using var build = begun.Value;
        _ = await build.WriteFiles([new FileRecord("src/A.cs", "file-hash", 10, "csharp", Parsed: true, [symbol])], token);
        var layer = new EmbeddingsLayer(new FakeEmbedder { SkipTextsContaining = "REFUSED" }, TimeProvider.System);
        await using var stage = (await store.OpenVectorStage(_repo, token)).Value;
        var candidates = (await build.EmbedCandidates(after: null, 100, token)).Value;
        var answer = (await layer.Make(new EmbedPage(CodeIndexSettings.Default.Embeddings, stage, candidates, new EmbeddingProgress(0, 1), new Progress<string>()), token)).Value;
        _ = await layer.Write(build, stage, CodeIndexSettings.Default.Embeddings, answer, token);
        var published = await build.Publish(new IndexMeta(_old, "main", _now, CodeIndexRules.SchemaVersion, "parser-1", LockSha: "lock-1", new IndexCounts(0, 0, 0)), token);
        return Built([.. published.Value.Layers.Select(static l => new LayerStatus(l.Layer, l.State, l.Code, l.Detail))]);
    }

    [Fact, Trait("Lane", "unit")]
    public void No_repos_is_one_ok_row() =>
        Assert.Equal([("code-index", CheckState.Ok)], CodeIndexDoctor.Rows(new([], [], []), _now).Select(static c => (c.Name, c.State)));

    private static DoctorCheck Row(string name, CodeIndexDoctor.Probes probes) =>
        CodeIndexDoctor.Rows(new([Built(Ok(LayerName.Structure))], [], []), _now, probes).Single(c => c.Name == name);

    private static CodeIndexDoctor.Probes Probes(LockState state, Kernel.Result<Kernel.Unit>? model = null, bool enabled = true) =>
        new(new CodeIndexDoctor.ModelProbe(enabled, model ?? Kernel.Unit.Value), state);

    [Theory, Trait("Lane", "unit")]
    [InlineData(LockState.Matches, CheckState.Ok, "parses and matches")]
    [InlineData(LockState.Mismatch, CheckState.Warn, "does not match")]
    [InlineData(LockState.Unparsable, CheckState.Warn, "does not parse")]
    [InlineData(LockState.Missing, CheckState.Warn, "was not found")]
    public void The_lock_row_reports_what_the_lock_file_check_found(LockState state, CheckState expected, string words)
    {
        var row = Row("code-index:lock", Probes(state));

        Assert.Equal(expected, row.State);
        Assert.Contains(words, row.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_unreachable_embedding_server_is_a_warning_from_the_live_probe()
    {
        var row = Row("code-index:ollama", Probes(LockState.Matches, CodeIndexErrors.EmbeddingServerFailed.With("no answer")));

        Assert.Equal(CheckState.Warn, row.State);
        Assert.Contains("SND-CODEIDX-006", row.Detail, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_reachable_server_with_the_pinned_model_is_ok_and_embeddings_off_is_a_warning()
    {
        Assert.Equal(CheckState.Ok, Row("code-index:ollama", Probes(LockState.Matches)).State);
        Assert.Equal(CheckState.Warn, Row("code-index:ollama", Probes(LockState.Matches, enabled: false)).State);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_live_only_repo_is_checked_too_owner_q102_CIX_L59()
    {
        var rig = new CodeIndexJobsRig();
        await rig.Approve(TestContext.Current.CancellationToken);
        var fresh = new SindriProfile(1, "thor", Repos: [new RepoEntry("demo", "/work/demo"), new RepoEntry("other", "/work/other"), new RepoEntry("fresh", "/work/fresh")]);
        rig.Harness.Profiles.Live = new LoadedProfile(fresh, Core.Ids.ProfileHash.From(new string('a', 64)), "/home/profile.yaml");
        _ = rig.Index.WithIndex(CodeIndexJobsRig.Fresh, CodeIndexJobsRig.Old);
        var doctor = new CodeIndexDoctor(rig.Index, rig.Heads, rig.Jobs, new CodeIndexProbes(new FakeEmbedder(), new FakePins()), rig.Harness.Clock, rig.Harness.Profiles, new NoPauses());
        var approved = (await rig.Harness.Profiles.Latest(TestContext.Current.CancellationToken)).Value;

        var rows = await doctor.Check(approved, TestContext.Current.CancellationToken);

        Assert.Contains(rows, static r => r.Name == "code-index:fresh");
    }
}
