using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects.Facts;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Pure Linear project grouping on a board (issue 5253): stable project IDs, same-named projects, moved issues, unlinked PRs, reopened siblings, blocker separation, and staleness.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardProjectGrouperTests
{
    private const string ProjectA = "linear:project/11111111-1111-4111-8111-111111111111";
    private const string ProjectB = "linear:project/22222222-2222-4222-8222-222222222222";

    private static readonly DateTimeOffset _now = KnownInstants.Epoch;
    private static readonly BoardId _boardId = BoardId.From("brd-1");
    private static readonly BoardRow _board = new(_boardId, "Engineering", ["To Do", "In Progress", "In Review", "Done"], "acme/app", _now);
    private static readonly ProjectSourceFreshness _fresh = new("linear-projects", Usable: true, _now.AddMinutes(-5), LastCode: null);

    [Fact]
    public void Groups_cards_by_stable_project_key_keeping_same_named_projects_separate_and_putting_unmatched_in_ungrouped()
    {
        var c1 = Card("crd-1", "In Progress", "Checkout API", "ENG-1");
        var c2 = Card("crd-2", "To Do", "Checkout UI", "ENG-2");
        var c3 = Card("crd-3", "To Do", "Local chore");
        var prOnly = new BoardPrOnlyCard(Pr(42, ReviewCi.Pass), BoardPrOnlyCard.InReview, [], []);
        var composed = new ComposedBoard(_board, [c1, c2, c3], [prOnly], LeftBehind: 0, Github: null);
        var cardProjects = new Dictionary<BoardCardId, string>
        {
            [c1.Card.Id] = ProjectA,
            [c2.Card.Id] = ProjectB,
        };
        var facts = new Dictionary<string, LinearProjectFact>(StringComparer.Ordinal)
        {
            [ProjectA] = ProjectFact(ProjectA, "Checkout", openIssues: 3),
            [ProjectB] = ProjectFact(ProjectB, "Checkout", openIssues: 7),
        };

        var grouped = BoardProjectGrouper.Apply(composed, cardProjects, facts, _fresh, _now);

        Assert.NotNull(grouped.ProjectGroups);
        Assert.False(grouped.ProjectGroups.Stale);
        Assert.Equal(3, grouped.ProjectGroups.Groups.Count);
        string?[] expectedKeys = [ProjectA, ProjectB, null];
        string?[] expectedNames = ["Checkout", "Checkout", null];
        BoardCardId[] expectedCards0 = [c1.Card.Id];
        BoardCardId[] expectedCards1 = [c2.Card.Id];
        BoardCardId[] expectedCards2 = [c3.Card.Id];
        Assert.Equal(expectedKeys, [.. grouped.ProjectGroups.Groups.Select(static g => g.Key)], StringComparer.Ordinal);
        Assert.Equal(expectedNames, [.. grouped.ProjectGroups.Groups.Select(static g => g.Name)], StringComparer.Ordinal);
        Assert.Equal(expectedCards0, grouped.ProjectGroups.Groups[0].Cards);
        Assert.Equal(expectedCards1, grouped.ProjectGroups.Groups[1].Cards);
        Assert.Equal(expectedCards2, grouped.ProjectGroups.Groups[2].Cards);
        string[] expectedPrOnly = ["acme/app#42"];
        Assert.Equal(expectedPrOnly, grouped.ProjectGroups.Groups[2].PrOnly, StringComparer.Ordinal);
        Assert.Equal(2, grouped.ProjectGroups.Groups[2].OpenCards);
        AssertCountsReconcile(grouped);
    }

    [Fact]
    public void Moved_issue_moves_card_between_projects_preserving_card_id_and_reconciling_counts()
    {
        var c1 = Card("crd-1", "In Progress", "Retry payments", "ENG-1");
        var c2 = Card("crd-2", "To Do", "Billing export", "ENG-2");
        var composed = new ComposedBoard(_board, [c1, c2], [], LeftBehind: 0, Github: null);
        var facts = new Dictionary<string, LinearProjectFact>(StringComparer.Ordinal)
        {
            [ProjectA] = ProjectFact(ProjectA, "Checkout", openIssues: 2),
            [ProjectB] = ProjectFact(ProjectB, "Billing", openIssues: 4),
        };

        var before = BoardProjectGrouper.Apply(composed, new Dictionary<BoardCardId, string> { [c1.Card.Id] = ProjectA, [c2.Card.Id] = ProjectB }, facts, _fresh, _now);
        var moved = BoardProjectGrouper.Apply(composed, new Dictionary<BoardCardId, string> { [c1.Card.Id] = ProjectB, [c2.Card.Id] = ProjectB }, facts, _fresh, _now);
        var cleared = BoardProjectGrouper.Apply(composed, new Dictionary<BoardCardId, string> { [c2.Card.Id] = ProjectB }, facts, _fresh, _now);

        Assert.Equal(2, before.ProjectGroups!.Groups.Count);
        var onlyB = Assert.Single(moved.ProjectGroups!.Groups);
        Assert.Equal((ProjectB, 2, 0), (onlyB.Key, onlyB.OpenCards, onlyB.DoneCards));
        BoardCardId[] expectedBoth = [c1.Card.Id, c2.Card.Id];
        Assert.Equal(expectedBoth, onlyB.Cards);
        AssertCountsReconcile(moved);

        string?[] expectedCleared = [ProjectB, null];
        BoardCardId[] expectedUngrouped = [c1.Card.Id];
        Assert.Equal(expectedCleared, [.. cleared.ProjectGroups!.Groups.Select(static g => g.Key)], StringComparer.Ordinal);
        Assert.Equal(expectedUngrouped, cleared.ProjectGroups.Groups[1].Cards);
        AssertCountsReconcile(cleared);
    }

    [Fact]
    public void Reopened_sibling_reconciles_open_done_and_merged_pr_counts_without_conflating_blockers()
    {
        var doneCard = Card("crd-done", "Done", "Ship webhook", "ENG-1", primaryPr: "acme/app#10");
        var blockedCard = Card("crd-open", "In Progress", "Handle retries", "ENG-2", pr: Pr(11, ReviewCi.Fail)) with
        {
            Decisions = [HomeRowId.From("need:meta:default/q1"), HomeRowId.From("need:meta:default/q2")],
        };
        var map = new Dictionary<BoardCardId, string> { [doneCard.Card.Id] = ProjectA, [blockedCard.Card.Id] = ProjectA };
        var facts = new Dictionary<string, LinearProjectFact>(StringComparer.Ordinal) { [ProjectA] = ProjectFact(ProjectA, "Checkout", openIssues: 5) };

        var before = BoardProjectGrouper.Apply(new ComposedBoard(_board, [doneCard, blockedCard], [], LeftBehind: 0, Github: null), map, facts, _fresh, _now);
        var groupBefore = Assert.Single(before.ProjectGroups!.Groups);
        Assert.Equal((1, 1, 1, 2, 1, 5), (groupBefore.OpenCards, groupBefore.DoneCards, groupBefore.MergedPrs, groupBefore.BlockedDecisions, groupBefore.ProofGaps, groupBefore.OutstandingRequirements));
        AssertCountsReconcile(before);

        var reopened = doneCard with { Card = doneCard.Card with { Column = "In Progress", Reopened = new BoardCardReopen("regression", "acme/app#12", _now) } };
        var after = BoardProjectGrouper.Apply(new ComposedBoard(_board, [reopened, blockedCard], [], LeftBehind: 0, Github: null), map, facts, _fresh, _now);
        var groupAfter = Assert.Single(after.ProjectGroups!.Groups);
        Assert.Equal((2, 0, 0, 2, 1, 5), (groupAfter.OpenCards, groupAfter.DoneCards, groupAfter.MergedPrs, groupAfter.BlockedDecisions, groupAfter.ProofGaps, groupAfter.OutstandingRequirements));
        AssertCountsReconcile(after);
    }

    [Fact]
    public void Flags_stale_project_data_when_linear_sync_is_missing_failing_or_old_and_keeps_unconfigured_boards_clean()
    {
        var localCard = Card("crd-local", "To Do", "Manual task");
        var linearCard = Card("crd-lin", "To Do", "Linear task", "ENG-1");
        var emptyMap = new Dictionary<BoardCardId, string>();
        var emptyFacts = new Dictionary<string, LinearProjectFact>(StringComparer.Ordinal);

        var unconfigured = BoardProjectGrouper.Apply(new ComposedBoard(_board, [localCard], [], LeftBehind: 0, Github: null), emptyMap, emptyFacts, linearFreshness: null, _now);
        Assert.False(unconfigured.ProjectGroups!.Stale);
        Assert.Null(unconfigured.ProjectGroups.StaleReason);

        var missingForLinear = BoardProjectGrouper.Apply(new ComposedBoard(_board, [linearCard], [], LeftBehind: 0, Github: null), emptyMap, emptyFacts, linearFreshness: null, _now);
        Assert.True(missingForLinear.ProjectGroups!.Stale);
        Assert.NotNull(missingForLinear.ProjectGroups.StaleReason);

        var failing = BoardProjectGrouper.Apply(new ComposedBoard(_board, [linearCard], [], LeftBehind: 0, Github: null), emptyMap, emptyFacts, new ProjectSourceFreshness("linear-projects", Usable: false, _now, "SND-INDEX-401"), _now);
        Assert.True(failing.ProjectGroups!.Stale);
        Assert.Contains("SND-INDEX-401", failing.ProjectGroups.StaleReason, StringComparison.Ordinal);

        var old = BoardProjectGrouper.Apply(new ComposedBoard(_board, [linearCard], [], LeftBehind: 0, Github: null), emptyMap, emptyFacts, new ProjectSourceFreshness("linear-projects", Usable: true, _now - BoardProjectGrouper.StaleAfter - TimeSpan.FromMinutes(1), LastCode: null), _now);
        Assert.True(old.ProjectGroups!.Stale);
        Assert.NotNull(old.ProjectGroups.StaleReason);
    }

    [Fact]
    public void Finished_cards_count_as_done_in_their_project_and_a_reopened_one_counts_as_open_again()
    {
        var open = Card("crd-1", "In Progress", "Retry payments", "ENG-1");
        var archived = Card("crd-2", "Done", "Ship receipts", "ENG-2", primaryPr: "acme/app#7").Card;
        var cardProjects = new Dictionary<BoardCardId, string> { [open.Card.Id] = ProjectA, [archived.Id] = ProjectB };
        var facts = new Dictionary<string, LinearProjectFact>(StringComparer.Ordinal) { [ProjectB] = ProjectFact(ProjectB, "Billing", openIssues: 0) };
        var composed = new ComposedBoard(_board, [open], [], LeftBehind: 0, Github: null) { Finished = [archived], FinishedCount = 1, FinishedMerged = new HashSet<BoardCardId> { archived.Id } };

        var grouped = BoardProjectGrouper.Apply(composed, cardProjects, facts, _fresh, _now);
        var reopened = BoardProjectGrouper.Apply(
            composed with { Cards = [open, Card("crd-2", "In Progress", "Ship receipts", "ENG-2")], Finished = [] }, cardProjects, facts, _fresh, _now);

        var done = Assert.Single(grouped.ProjectGroups!.Groups, static g => string.Equals(g.Key, ProjectB, StringComparison.Ordinal));
        Assert.Equal((0, 1, 1), (done.OpenCards, done.DoneCards, done.MergedPrs));
        Assert.Empty(done.Cards);
        var again = Assert.Single(reopened.ProjectGroups!.Groups, static g => string.Equals(g.Key, ProjectB, StringComparison.Ordinal));
        Assert.Equal((1, 0, 0), (again.OpenCards, again.DoneCards, again.MergedPrs));
    }

    [Fact]
    public void Only_a_pull_request_that_merged_counts_as_merged()
    {
        var open = Card("crd-1", "Done", "Still open", "ENG-1", pr: Pr(9, ReviewCi.Pass));
        var closed = Card("crd-2", "Done", "Closed unmerged", "ENG-2", primaryPr: "acme/app#10") with { PrMerged = false };
        var merged = Card("crd-3", "Done", "Merged", "ENG-3", primaryPr: "acme/app#11") with { PrMerged = true };
        var archived = Card("crd-4", "Done", "Archived, closed unmerged", "ENG-4", primaryPr: "acme/app#12").Card;
        var cardProjects = new Dictionary<BoardCardId, string> { [open.Card.Id] = ProjectA, [closed.Card.Id] = ProjectA, [merged.Card.Id] = ProjectA, [archived.Id] = ProjectA };
        var composed = new ComposedBoard(_board, [open, closed, merged], [], LeftBehind: 0, Github: null) { Finished = [archived], FinishedCount = 1 };

        var grouped = BoardProjectGrouper.Apply(composed, cardProjects, new Dictionary<string, LinearProjectFact>(StringComparer.Ordinal), _fresh, _now);

        var group = Assert.Single(grouped.ProjectGroups!.Groups);
        Assert.Equal((4, 1), (group.DoneCards, group.MergedPrs));
    }

    private static void AssertCountsReconcile(ComposedBoard composed)
    {
        var groups = composed.ProjectGroups!.Groups;
        Assert.Equal(composed.Cards.Count, groups.Sum(static g => g.Cards.Count));
        Assert.Equal(composed.PrOnly.Count, groups.Sum(static g => g.PrOnly.Count));
        Assert.Equal(composed.SessionOnly?.Count ?? 0, groups.Sum(static g => g.SessionOnly?.Count ?? 0));
        foreach (var group in groups)
        {
            Assert.Equal(group.Cards.Count + group.PrOnly.Count + (group.SessionOnly?.Count ?? 0), group.OpenCards + group.DoneCards);
            Assert.True(group.MergedPrs <= group.DoneCards);
        }
    }

    private static BoardCardView Card(string id, string column, string title, string? issueKey = null, string? primaryPr = null, BoardPrStatus? pr = null) =>
        new(new BoardCardRow(BoardCardId.From(id), _boardId, column, title, issueKey, primaryPr ?? pr?.Pr, HandsOff: false, Version: 1, _now), pr, [], []);

    private static BoardPrStatus Pr(int number, ReviewCi ci) =>
        new(
            string.Create(CultureInfo.InvariantCulture, $"acme/app#{number}"),
            string.Create(CultureInfo.InvariantCulture, $"PR {number}"),
            "sam",
            string.Create(CultureInfo.InvariantCulture, $"https://github.com/acme/app/pull/{number}"),
            Draft: false,
            BoardReview.None,
            ci,
            Conflict: false,
            _now,
            Radar: null);

    private static LinearProjectFact ProjectFact(string key, string title, int openIssues) =>
        new(key, title, Description: null, $"https://linear.app/acme/project/{title.ToLowerInvariant()}", "started", Health: null, DueAt: null, Lead: null, LeadIsOwner: true, _now, ClosedAt: null, openIssues, Counting: false, _now);
}
