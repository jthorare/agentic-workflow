using System.Globalization;
using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Projects.Truth;
using Aw.Sindri.Core.Projects.TruthSources;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Projects;

/// <summary>Per-PR conflict, changes requested and redSince fields on project truth (issue 3720).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectTruthPrBlockersTests
{
    private const string Api = "acme/api";
    private static readonly DateTimeOffset _now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private static readonly ProjectSources _apiOnly = new([Api], []);
    private static readonly ProjectPrState[] _precedence =
    [
        ProjectPrState.Draft,
        ProjectPrState.Conflict,
        ProjectPrState.CiRed,
        ProjectPrState.ChangesRequested,
        ProjectPrState.Waiting,
        ProjectPrState.Unknown,
        ProjectPrState.Ready,
    ];

    private static ReviewPull Pull(int number, bool draft = false, bool? mergeable = null, string[]? requested = null, ReviewedAt[]? reviews = null, bool reviewersRead = true) =>
        new(Api, number, $"PR {number.ToString(CultureInfo.InvariantCulture)}", "sam", draft, _now.AddDays(-5), _now.AddDays(-1), "abc", requested ?? [], reviews ?? [], reviewersRead, [], $"https://github.com/{Api}/pull/{number.ToString(CultureInfo.InvariantCulture)}", mergeable);

    private static string Key(int number) => $"{Api}#{number.ToString(CultureInfo.InvariantCulture)}";

    private static ProjectTruthInputs Inputs(ReviewPull[] pulls, Dictionary<string, ReviewSummary>? summaries = null, bool noSummaries = false)
    {
        var all = new Dictionary<string, ReviewSummary>(StringComparer.Ordinal);
        if (!noSummaries)
        {
            foreach (var pull in pulls)
            {
                all[Key(pull.Number)] = new ReviewSummary("abc", ReviewCi.Pass, RequiredOpen: null, _now.AddDays(-1));
            }
        }

        foreach (var (key, summary) in summaries ?? new Dictionary<string, ReviewSummary>(StringComparer.Ordinal))
        {
            all[key] = summary;
        }

        return new(_apiOnly, new ProjectTruthFacts(pulls, all, [], [], Owner: null), _now);
    }

    [Fact]
    public void A_conflicted_pr_sets_conflict_state_and_flag_and_omits_unknown_fields_in_json()
    {
        var conflicted = Pull(1, mergeable: false);
        var unknown = Pull(2, mergeable: null, reviewersRead: false);

        var truth = ProjectTruths.Build(Inputs([conflicted, unknown]));

        var first = truth.OpenPrs.Single(static p => p.Number == 1);
        var second = truth.OpenPrs.Single(static p => p.Number == 2);
        Assert.Equal((ProjectPrState.Conflict, (bool?)true, (bool?)false, (DateTimeOffset?)null), (first.State, first.Conflict, first.ChangesRequested, first.RedSince));
        Assert.Equal((ProjectPrState.Ready, (bool?)null, (bool?)null, (DateTimeOffset?)null), (second.State, second.Conflict, second.ChangesRequested, second.RedSince));
        var json = Encoding.UTF8.GetString(AwJson.Serialize(second, SliceHarness.Json));
        Assert.DoesNotContain("\"conflict\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"changesRequested\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("\"redSince\"", json, StringComparison.Ordinal);
    }

    [Fact]
    public void A_pr_with_changes_requested_sets_changes_requested_state_and_flag_and_unknown_review_state_stays_null()
    {
        var changed = Pull(1, mergeable: true, reviews: [new ReviewedAt("ana", "abc", NewCommits: 0, State: "CHANGES_REQUESTED")]);
        var legacy = Pull(2, mergeable: true, reviews: [new ReviewedAt("ana", "abc", NewCommits: 0, State: null)]);

        var truth = ProjectTruths.Build(Inputs([changed, legacy]));

        var first = truth.OpenPrs.Single(static p => p.Number == 1);
        var second = truth.OpenPrs.Single(static p => p.Number == 2);
        Assert.Equal((ProjectPrState.ChangesRequested, (bool?)false, (bool?)true), (first.State, first.Conflict, first.ChangesRequested));
        Assert.Equal((ProjectPrState.Ready, (bool?)false, (bool?)null), (second.State, second.Conflict, second.ChangesRequested));
    }

    [Fact]
    public void A_pr_that_is_both_conflicted_and_red_keeps_conflict_state_and_carries_red_since()
    {
        var failedAt = _now.AddDays(-3);
        var summary = new ReviewSummary("abc", ReviewCi.Fail, RequiredOpen: null, _now.AddHours(-1), FailedAt: failedAt);
        var summaries = new Dictionary<string, ReviewSummary>(StringComparer.Ordinal) { [Key(1)] = summary };

        var truth = ProjectTruths.Build(Inputs([Pull(1, mergeable: false), Pull(2, mergeable: true)], summaries));

        var pr = truth.OpenPrs.Single(static p => p.Number == 1);
        Assert.Equal((ProjectPrState.Conflict, (bool?)true, (DateTimeOffset?)failedAt, (DateTimeOffset?)failedAt), (pr.State, pr.Conflict, pr.RedSince, pr.DecidedAt));
        Assert.Equal("Off track: 1 of 2 PRs red for 3 d, 1 with conflicts", truth.Health!.Reason);
    }

    [Fact]
    public void Precedence_is_draft_over_conflict_over_ci_red_over_changes_requested_over_waiting_over_unknown_over_ready()
    {
        var red = new ReviewSummary("abc", ReviewCi.Fail, RequiredOpen: null, _now.AddHours(-2));
        ReviewPull[] pulls =
        [
            Pull(1, draft: true, mergeable: false, requested: ["ana"], reviews: [new ReviewedAt("ana", "abc", NewCommits: 0, State: "CHANGES_REQUESTED")]),
            Pull(2, mergeable: false, requested: ["ana"], reviews: [new ReviewedAt("ana", "abc", NewCommits: 0, State: "CHANGES_REQUESTED")]),
            Pull(3, mergeable: true, requested: ["ana"], reviews: [new ReviewedAt("ana", "abc", NewCommits: 0, State: "CHANGES_REQUESTED")]),
            Pull(4, mergeable: true, requested: ["ana"], reviews: [new ReviewedAt("ana", "abc", NewCommits: 0, State: "CHANGES_REQUESTED")]),
            Pull(5, mergeable: true, requested: ["ana"]),
            Pull(6, mergeable: true),
            Pull(7, mergeable: true),
        ];
        var summaries = new Dictionary<string, ReviewSummary>(StringComparer.Ordinal)
        {
            [Key(1)] = red,
            [Key(2)] = red,
            [Key(3)] = red,
            [Key(4)] = new("abc", ReviewCi.Pass, RequiredOpen: null, _now.AddHours(-1)),
            [Key(5)] = new("abc", ReviewCi.Pass, RequiredOpen: null, _now.AddHours(-1)),
            [Key(7)] = new("abc", ReviewCi.Pass, RequiredOpen: null, _now.AddHours(-1)),
        };

        var truth = ProjectTruths.Build(Inputs(pulls, summaries, noSummaries: true));

        ProjectPrState[] states = [.. truth.OpenPrs.OrderBy(static p => p.Number).Select(static p => p.State)];
        Assert.Equal(_precedence, states);
    }

    [Fact]
    public void A_draft_leaves_conflict_changes_requested_and_red_since_absent()
    {
        var summaries = new Dictionary<string, ReviewSummary>(StringComparer.Ordinal)
        {
            [Key(1)] = new("abc", ReviewCi.Fail, RequiredOpen: null, _now.AddHours(-2)),
        };
        var draft = Pull(1, draft: true, mergeable: false, reviews: [new ReviewedAt("ana", "abc", NewCommits: 0, State: "CHANGES_REQUESTED")]);

        var truth = ProjectTruths.Build(Inputs([draft], summaries));

        var pr = Assert.Single(truth.OpenPrs);
        Assert.Equal((ProjectPrState.Draft, (bool?)null, (bool?)null, (DateTimeOffset?)null, (DateTimeOffset?)null), (pr.State, pr.Conflict, pr.ChangesRequested, pr.RedSince, pr.DecidedAt));
    }
}
