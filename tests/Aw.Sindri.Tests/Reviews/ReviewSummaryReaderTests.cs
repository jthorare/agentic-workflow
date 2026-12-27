using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Forge;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.Reviews;
using Aw.Sindri.Features.ListReviews;
using Aw.Sindri.Infrastructure.Reviews;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Forge;
using Aw.Sindri.Tests.Ledger;
using Aw.Sindri.Tests.Server;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Tests.Reviews.ReviewPulls;

namespace Aw.Sindri.Tests.Reviews;

/// <summary>The per-head summary behind a row's CI and required checks (PR review page spec §6.1, §6.2 "Cache"): stored first, built from the forge for a head with none, kept when the forge fails.</summary>
[Lane(TestLane.Integration)]
public sealed class ReviewSummaryReaderTests : IDisposable
{
    private readonly TempHome _home = new();
    private readonly FakePullRequests _forge = new(["github.com"]);
    private readonly FileReviewSummaries _cache;
    private readonly ListLogger<ReviewSummaryReader> _log = new();
    private readonly ReviewSummaryReader _reader;

    public ReviewSummaryReaderTests()
    {
        _cache = new FileReviewSummaries(new FakeSindriHome(_home.Path));
        _reader = new ReviewSummaryReader(_cache, _forge, new FakeTimeProvider(KnownInstants.Epoch), _log);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static PrReviewSettings Strict() => new(
        Settings: new Dictionary<string, PrReviewSettingsEntry>(StringComparer.Ordinal)
        {
            ["strict"] = new(Checks: [new PrReviewCheck("ui", "UI tests ran", Need: new PrReviewNeed(Ci: "ui-tests")), new PrReviewCheck("ran", "I ran it", Need: new PrReviewNeed(Manual: true))]),
        },
        Projects: [new PrReviewProject("prj_1", ["acme/api"], Settings: "strict")]);

    public void Dispose() => _home.Dispose();

    private FakePull Seed(int number, string sha, params PullCheckRun[] runs)
    {
        var pull = _forge.Add(new PullRepo("github.com", "acme", "api"), "feat/x", sha);
        pull.Checks = new PullChecks(PullChecksState.Pending, sha, [], Passed: 0, Pending: 0, runs);
        Assert.Equal(number, pull.Number);
        return pull;
    }

    [Fact]
    public async Task A_head_with_a_stored_summary_costs_no_forge_call()
    {
        var stored = new ReviewSummary(Head, ReviewCi.Pass, 0, KnownInstants.Epoch, Known: RequiredChecksKnown.Decided);
        _ = await _cache.Write(new ReviewPullRef("acme", "api", 1), stored, Token);

        var read = await _reader.Read([Pull(number: 1, url: "https://github.com/acme/api/pull/1")], Strict(), Token);

        Assert.Equal(stored, read[("acme/api", 1)]);
        Assert.Empty(_forge.Calls);
    }

    [Fact]
    public async Task A_stored_running_summary_is_rebuilt_from_the_forge()
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "success", Head));
        _ = await _cache.Write(new ReviewPullRef("acme", "api", 1), new ReviewSummary(Head, ReviewCi.Running, 1, KnownInstants.Epoch.AddMinutes(-1)), Token);

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], Strict(), Token);

        Assert.Equal(ReviewCi.Pass, read[("acme/api", 1)].Ci);
    }

    [Fact]
    public async Task A_failing_head_keeps_when_its_oldest_failing_check_completed_and_a_run_with_no_time_leaves_it_out()
    {
        var first = KnownInstants.Epoch.AddDays(-3);
        var pull = Seed(1, Head,
            new PullCheckRun("lint", "github-actions", "failure", Head, CompletedAt: first.AddDays(1)),
            new PullCheckRun("ui-tests", "github-actions", "failure", Head, CompletedAt: first),
            new PullCheckRun("unit", "github-actions", "failure", Head),
            new PullCheckRun("docs", "github-actions", "success", Head, CompletedAt: first.AddDays(-5)));

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], Strict(), Token);

        Assert.Equal((ReviewCi.Fail, (DateTimeOffset?)first), (read[("acme/api", 1)].Ci, read[("acme/api", 1)].FailedAt));
    }

    [Theory]
    [InlineData("Bash tests", "Bash tests")]
    [InlineData("Bash tests and 1 more", "Bash tests", "lane budgets")]
    [InlineData("Bash tests", "Bash tests", "Bash tests")]   // two workflows that name a job alike
    public async Task A_head_with_only_cancelled_checks_names_them_and_is_read_again(string said, params string[] cancelled)
    {
        var pull = Seed(1, Head, [new PullCheckRun("unit", "github-actions", "success", Head), .. cancelled.Select(static n => new PullCheckRun(n, "github-actions", "cancelled", Head))]);

        var first = (await _reader.Read([Pull(number: 1, url: pull.Link)], Strict(), Token))[("acme/api", 1)];
        pull.Checks = new PullChecks(PullChecksState.Passing, Head, [], Passed: 1, Pending: 0, [new PullCheckRun("Bash tests", "github-actions", "success", Head)]);
        var second = (await _reader.Read([Pull(number: 1, url: pull.Link)], Strict(), Token))[("acme/api", 1)];

        Assert.Equal((ReviewCi.Cancelled, said, null), (first.Ci, first.NotRun, first.FailedAt));
        Assert.Equal((ReviewCi.Pass, null), (second.Ci, second.NotRun));
    }

    [Fact]
    public async Task A_cancelled_check_beside_one_that_still_runs_reads_as_running_and_names_nothing_yet()
    {
        var pull = Seed(1, Head, new PullCheckRun("Bash tests", "github-actions", "cancelled", Head), new PullCheckRun("unit", "github-actions", "pending", Head));

        var read = (await _reader.Read([Pull(number: 1, url: pull.Link)], Strict(), Token))[("acme/api", 1)];

        Assert.Equal((ReviewCi.Running, null), (read.Ci, read.NotRun));
    }

    [Fact]
    public async Task A_failing_head_whose_runs_carry_no_time_has_no_failed_at()
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "failure", Head));

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], Strict(), Token);

        Assert.Null(read[("acme/api", 1)].FailedAt);
    }

    [Fact]
    public async Task A_PR_the_forge_does_not_have_skips_only_itself()
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "success", Head));
        List<ReviewPull> pulls = [Pull(number: 7, url: "https://github.com/acme/api/pull/7"), Pull(number: 1, url: pull.Link)];

        var read = await _reader.Read(pulls, Strict(), Token);

        Assert.Equal([("acme/api", 1)], read.Keys);
    }

    [Fact]
    public async Task A_summary_stored_under_the_forges_head_is_found_without_reading_the_files()
    {
        var pull = Seed(1, Old, new PullCheckRun("ui-tests", "github-actions", "success", Old));
        var stored = new ReviewSummary(Old, ReviewCi.Pass, 0, KnownInstants.Epoch, Known: RequiredChecksKnown.Decided);
        _ = await _cache.Write(new ReviewPullRef("acme", "api", 1), stored, Token);

        var read = await _reader.Read([Pull(number: 1, head: Head, url: pull.Link)], Strict(), Token);

        Assert.Equal(stored, read[("acme/api", 1)]);
        Assert.DoesNotContain(_forge.Calls, static c => string.Equals(c, "Files", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_body_or_manual_check_that_applies_leaves_the_count_undecided()   // the page decides those from the PR body and ticks; the list has neither (#5067)
    {
        var settings = new PrReviewSettings(
            Settings: new Dictionary<string, PrReviewSettingsEntry>(StringComparer.Ordinal)
            {
                ["s"] = new(Checks: [new PrReviewCheck("ui", "UI", Need: new PrReviewNeed(Ci: "ui-tests")), new PrReviewCheck("b", "Body", Need: new PrReviewNeed(Body: "tested")), new PrReviewCheck("m", "Manual", Need: new PrReviewNeed(Manual: true))]),
            },
            Projects: [new PrReviewProject("prj_1", ["acme/api"], Settings: "s")]);
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "failure", Head));

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], settings, Token);

        var summary = read[("acme/api", 1)];
        Assert.Null(summary.RequiredOpen);
        Assert.Equal(RequiredChecksKnown.Undecided, summary.Known);
    }

    [Fact]
    public async Task A_head_with_none_is_read_decided_and_stored()
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "success", Head));
        pull.Files = [new PullFile("src/A.cs", PreviousPath: null, PullFileStatus.Modified, 1, 0, Patch: null)];

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], Only(new PrReviewCheck("ui", "UI tests ran", Need: new PrReviewNeed(Ci: "ui-tests"))), Token);

        var summary = read[("acme/api", 1)];
        Assert.Equal((Head, ReviewCi.Pass, 0, (RequiredChecksKnown?)RequiredChecksKnown.Decided), (summary.Sha, summary.Ci, summary.RequiredOpen, summary.Known));   // ui passed: decided, none open
        var stored = await _cache.Read(new ReviewPullRef("acme", "api", 1), Head, Token);
        Assert.Equal(summary, stored.Value);
    }

    [Fact]
    public async Task A_running_head_the_list_cannot_decide_keeps_the_count_the_page_stored()   // the page counted the manual check open; the list's re-read of the still-running head must not wipe it (#5067)
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "pending", Head));
        _ = await _cache.Write(new ReviewPullRef("acme", "api", 1), new ReviewSummary(Head, ReviewCi.Running, 2, KnownInstants.Epoch.AddMinutes(-1), Known: RequiredChecksKnown.Decided), Token);

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], Strict(), Token);

        Assert.Equal((ReviewCi.Running, 2), (read[("acme/api", 1)].Ci, read[("acme/api", 1)].RequiredOpen));
        var stored = await _cache.Read(new ReviewPullRef("acme", "api", 1), Head, Token);
        Assert.Equal(2, stored.Value?.RequiredOpen);
    }

    [Fact]
    public async Task Once_CI_passes_the_list_drops_the_count_the_page_stored_while_it_ran()   // review of #5187: the page stored "2 open" (ui-tests running + the unticked manual check); ui-tests passes, the page would say "1 open", so the row must not keep "2 open"
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "success", Head));
        _ = await _cache.Write(new ReviewPullRef("acme", "api", 1), new ReviewSummary(Head, ReviewCi.Running, 2, KnownInstants.Epoch.AddMinutes(-1), Known: RequiredChecksKnown.Decided), Token);

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], Strict(), Token);

        var summary = read[("acme/api", 1)];
        Assert.Equal((ReviewCi.Pass, null, (RequiredChecksKnown?)RequiredChecksKnown.Undecided), (summary.Ci, summary.RequiredOpen, summary.Known));
        var stored = await _cache.Read(new ReviewPullRef("acme", "api", 1), Head, Token);
        Assert.Equal((ReviewCi.Pass, null), (stored.Value?.Ci, stored.Value?.RequiredOpen));
    }

    [Fact]
    public async Task A_settled_summary_stored_before_the_known_state_is_decided_once_more()   // review of #5187: an old summary.json has no "known" and a null count, which reads "No required checks" for a manual check
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "success", Head));
        pull.Files = [new PullFile("src/A.cs", PreviousPath: null, PullFileStatus.Modified, 1, 0, Patch: null)];
        var file = Path.Combine(_home.Path, "reviews", "cache", "acme", "api", "1", Head);
        _ = Directory.CreateDirectory(file);
        await File.WriteAllTextAsync(Path.Combine(file, "summary.json"), """{"sha":"__HEAD__","ci":"pass","requiredOpen":null,"at":"2026-11-01T10:00:00+00:00"}""".Replace("__HEAD__", Head, StringComparison.Ordinal), Token);

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], Only(new PrReviewCheck("qa", "QA pass", Need: new PrReviewNeed(Manual: true))), Token);

        Assert.Contains(_forge.Calls, static c => string.Equals(c, "Get", StringComparison.Ordinal));
        Assert.Equal(RequiredChecksKnown.Undecided, read[("acme/api", 1)].Known);
        Assert.Equal(RequiredChecksKnown.Undecided, (await _cache.Read(new ReviewPullRef("acme", "api", 1), Head, Token)).Value?.Known);
    }

    [Fact]
    public async Task A_PR_whose_settings_name_no_checks_has_no_required_count()
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "failure", Head));

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], review: null, Token);

        Assert.Equal((ReviewCi.Fail, null), (read[("acme/api", 1)].Ci, read[("acme/api", 1)].RequiredOpen));
    }

    [Fact]
    public async Task A_PR_whose_only_check_is_dropped_by_its_when_globs_has_no_required_count()   // the page shows "No required checks" for it too, so opening the page doesn't flip the row (#5066)
    {
        var settings = new PrReviewSettings(
            Settings: new Dictionary<string, PrReviewSettingsEntry>(StringComparer.Ordinal)
            {
                ["s"] = new(Checks: [new PrReviewCheck("docs", "Docs built", When: ["docs/**"], Need: new PrReviewNeed(Ci: "docs-build"))]),
            },
            Projects: [new PrReviewProject("prj_1", ["acme/api"], Settings: "s")]);
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "success", Head));
        pull.Files = [new PullFile("src/A.cs", PreviousPath: null, PullFileStatus.Modified, 1, 0, Patch: null)];

        var read = await _reader.Read([Pull(number: 1, url: pull.Link)], settings, Token);

        Assert.Null(read[("acme/api", 1)].RequiredOpen);
        var stored = await _cache.Read(new ReviewPullRef("acme", "api", 1), Head, Token);
        Assert.NotNull(stored.Value);
        Assert.Null(stored.Value.RequiredOpen);
    }

    [Fact]
    public async Task A_forge_failure_keeps_the_newest_summary_of_an_older_head()   // the PR is not on the fake forge, so Get answers an error
    {
        var older = new ReviewSummary(Old, ReviewCi.Running, 3, KnownInstants.Epoch.AddDays(-1));
        _ = await _cache.Write(new ReviewPullRef("acme", "api", 1), older, Token);

        var read = await _reader.Read([Pull(number: 1, url: "https://github.com/acme/api/pull/1")], Strict(), Token);

        Assert.Equal(older, read[("acme/api", 1)]);
    }

    [Fact]
    public async Task A_forge_failure_with_nothing_stored_leaves_the_row_without_a_summary()   // not on the fake forge: Get answers an error
    {

        var read = await _reader.Read([Pull(number: 1, url: "https://github.com/acme/api/pull/1")], Strict(), Token);

        Assert.Empty(read);
    }

    [Fact]
    public async Task A_refusal_stops_reading_new_heads_for_the_call()   // the host is not on the profile's list, so Get answers a refusal
    {
        var pulls = Enumerable.Range(1, 20).Select(n => Pull(number: n, url: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://other.example/acme/api/pull/{n}"))).ToList();

        var read = await _reader.Read(pulls, Strict(), Token);

        Assert.Empty(read);
        Assert.InRange(_forge.Calls.Count(static c => c == "Get"), 1, ReviewSummaryReader.MaxHeadsAtOnce);
    }

    [Fact]
    public async Task A_stored_running_summary_is_kept_once_the_pass_has_stopped()   // the first 20 are refused by the host check; the 21st has a running summary stored
    {
        var running = new ReviewSummary(Head, ReviewCi.Running, 1, KnownInstants.Epoch.AddMinutes(-1));
        _ = await _cache.Write(new ReviewPullRef("acme", "api", 21), running, Token);
        var pulls = Enumerable.Range(1, 21).Select(n => Pull(number: n, url: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://other.example/acme/api/pull/{n}"))).ToList();

        var read = await _reader.Read(pulls, Strict(), Token);

        Assert.Equal(running, read[("acme/api", 21)]);
        Assert.InRange(_forge.Calls.Count(static c => c == "Get"), 1, ReviewSummaryReader.MaxHeadsAtOnce);
    }

    [Fact]
    public async Task A_PR_with_no_head_or_link_uses_only_what_is_stored()
    {
        var read = await _reader.Read([Pull(number: 1, head: null), Pull(number: 2, url: null)], Strict(), Token);

        Assert.Empty(read);
        Assert.Empty(_forge.Calls);
    }

    private static Error RepoRefused() => SindriErrors.ForgeRepoRefused.With("AW-FORGE-009: The forge refused this request for the repo: Resource not accessible");

    [Fact]
    public async Task A_repo_the_forge_refuses_skips_its_PRs_and_not_the_other_repos()
    {
        _forge.GetFailuresByRepo["acme/locked"] = RepoRefused();
        var open = _forge.Add(new PullRepo("github.com", "acme", "api"), "feat/x", Head);
        open.Checks = new PullChecks(PullChecksState.Passing, Head, [], Passed: 1, Pending: 0, [new PullCheckRun("ui-tests", "github-actions", "success", Head)]);
        List<ReviewPull> pulls = [.. Enumerable.Range(1, 6).Select(n => Pull(repo: "acme/locked", number: n, url: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://github.com/acme/locked/pull/{n}"))), Pull(repo: "acme/api", number: 1, url: open.Link)];

        var read = await _reader.Read(pulls, Strict(), Token);

        Assert.Equal([("acme/api", 1)], read.Keys);
        Assert.Equal(ReviewCi.Pass, read[("acme/api", 1)].Ci);
    }

    [Fact]
    public async Task A_refused_repo_is_read_once_per_call()
    {
        _forge.GetFailuresByRepo["acme/locked"] = RepoRefused();
        var pulls = Enumerable.Range(1, 12).Select(n => Pull(repo: "acme/locked", number: n, url: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://github.com/acme/locked/pull/{n}"))).ToList();

        _ = await _reader.Read(pulls, Strict(), Token);

        Assert.InRange(_forge.Calls.Count(static c => c == "Get"), 1, ReviewSummaryReader.MaxHeadsAtOnce);   // only the first batch in flight reads; the rest see the repo is refused
    }

    [Fact]
    public async Task A_refused_repo_warns_once_per_call_with_SND_FORGE_005()
    {
        _forge.GetFailuresByRepo["acme/locked"] = RepoRefused();
        var pulls = Enumerable.Range(1, 12).Select(n => Pull(repo: "acme/locked", number: n, url: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://github.com/acme/locked/pull/{n}"))).ToList();

        _ = await _reader.Read(pulls, Strict(), Token);

        var line = Assert.Single(_log.Lines);
        Assert.StartsWith("SND-FORGE-005 the forge refused acme/locked", line, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_credential_error_still_stops_the_call()
    {
        _forge.GetFailure = SindriErrors.ForgeRefused.With("AW-FORGE-003: The forge credential is missing or was rejected");
        var open = _forge.Add(new PullRepo("github.com", "acme", "api"), "feat/x", Head);
        var pulls = Enumerable.Range(1, 12).Select(n => Pull(repo: "acme/other", number: n, url: string.Create(System.Globalization.CultureInfo.InvariantCulture, $"https://github.com/acme/other/pull/{n}"))).ToList();

        var read = await _reader.Read([.. pulls, Pull(repo: "acme/api", number: 1, url: open.Link)], Strict(), Token);

        Assert.Empty(read);
        Assert.InRange(_forge.Calls.Count(static c => c == "Get"), 1, ReviewSummaryReader.MaxHeadsAtOnce);
    }

    private static PrReviewSettings Only(params PrReviewCheck[] checks) => new(
        Settings: new Dictionary<string, PrReviewSettingsEntry>(StringComparer.Ordinal) { ["s"] = new(Checks: checks) },
        Projects: [new PrReviewProject("prj_1", ["acme/api"], Settings: "s")]);

    // why: the stored summary has only RequiredOpen, so the row's state word is where "can't decide" and "names no checks" part (#5067)
    private async Task<(int? Stored, ReviewRow Row)> ReadSrcOnlyPr(PrReviewSettings settings)
    {
        var pull = Seed(1, Head, new PullCheckRun("ui-tests", "github-actions", "success", Head));
        pull.Files = [new PullFile("src/A.cs", PreviousPath: null, PullFileStatus.Modified, 1, 0, Patch: null)];
        var record = Pull(number: 1, url: pull.Link);

        var read = await _reader.Read([record], settings, Token);

        var stored = await _cache.Read(new ReviewPullRef("acme", "api", 1), Head, Token);
        Assert.NotNull(stored.Value);
        var parts = ReviewListBuilder.Build(record.Author, [record], p => read.TryGetValue((p.Repo, p.Number), out var s) ? s : null, static _ => null);
        var row = Assert.Single(parts.Groups.SelectMany(static g => g.Sections).SelectMany(static s => s.Rows));
        return (stored.Value.RequiredOpen, row);
    }

    public static TheoryData<string> PageOnlyChecks => ["manual", "body"];

    [Theory]
    [MemberData(nameof(PageOnlyChecks))]
    public async Task A_page_only_check_alone_leaves_the_list_undecided_not_no_required_checks(string kind)   // the page counts the unticked manual check, or the unmatched body check, as 1 open (#5067)
    {
        var check = kind == "manual" ? new PrReviewCheck("qa", "QA pass", Need: new PrReviewNeed(Manual: true)) : new PrReviewCheck("tested", "Says how it was tested", Need: new PrReviewNeed(Body: "tested"));

        var (stored, row) = await ReadSrcOnlyPr(Only(check));

        Assert.Equal((null, null), (stored, row.RequiredOpen));
        Assert.NotEqual(ReviewRequiredState.NoneNamed, row.RequiredState, StringComparer.Ordinal);
        Assert.NotEqual(ReviewRequiredState.Counted, row.RequiredState, StringComparer.Ordinal);
    }

    [Fact]
    public async Task An_open_manual_check_beside_a_check_its_when_globs_drop_is_neither_no_required_checks_nor_none_open()   // the #5131 review's row: main stored 0, #5131 null + noneNamed, the page "1 open"
    {
        var settings = Only(new PrReviewCheck("qa", "QA pass", Need: new PrReviewNeed(Manual: true)), new PrReviewCheck("docs", "Docs built", When: ["docs/**"], Need: new PrReviewNeed(Ci: "docs-build")));

        var (stored, row) = await ReadSrcOnlyPr(settings);

        Assert.NotEqual(0, stored);
        Assert.NotEqual(ReviewRequiredState.NoneNamed, row.RequiredState, StringComparer.Ordinal);
        Assert.NotEqual("none open", row.RequiredText, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_CI_check_its_when_globs_drop_with_no_page_only_check_is_no_required_checks()   // control: green before and after the #5067 fix
    {
        var (stored, row) = await ReadSrcOnlyPr(Only(new PrReviewCheck("docs", "Docs built", When: ["docs/**"], Need: new PrReviewNeed(Ci: "docs-build"))));

        Assert.Null(stored);
        Assert.Equal(ReviewRequiredState.NoneNamed, row.RequiredState);
    }

    [Fact]
    public async Task A_manual_check_its_when_globs_drop_does_not_count_as_undecided()   // control: the page drops it by the same globs and says "No required checks"
    {
        var (stored, row) = await ReadSrcOnlyPr(Only(new PrReviewCheck("qa", "QA pass", When: ["docs/**"], Need: new PrReviewNeed(Manual: true))));

        Assert.Null(stored);
        Assert.Equal(ReviewRequiredState.NoneNamed, row.RequiredState);
    }
}
