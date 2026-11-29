using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Projects.Sources;
using Aw.Sindri.Core.Projects.TruthSources;
using Aw.Sindri.Core.Reviews;

namespace Aw.Sindri.Tests.Projects;

/// <summary>#4499 PR 4: a tree link and GitHub's branch search move into the typed branch sources when they are written, a named item's own PRs count, and a link with a query is refused again.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectLinkSourcesTests
{
    private const string Item = "ITM-0123456789abcdef0123456789abcdef";
    private const string Repo = "https://github.com/acme/api";
    private const string Tree = "https://github.com/acme/api/tree/feat/login-form";
    private const string Search = "https://github.com/acme/api/branches/all?query=fix%2F";
    private static readonly DateTimeOffset _now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private readonly CommandId _command = new SequentialIdGenerator().New<CommandId>();

    private static BranchSource Branch(string name, bool prefix = false, string repo = "acme/api") => new(repo, name, prefix);

    private Result<ProjectAttached> Attach(params string[] links) =>
        ProjectDecisions.Attach(_command, ProjectRows.HandMadeId, new ProjectDraft(Linear: null, "Kitchen", State: null, links, Notes: null, Target: null), [], led: false);

    private static ProjectAttachedRow Row(IReadOnlyList<string> links, IReadOnlyList<BranchSource>? branches = null) =>
        new(ProjectRows.HandMadeId, Linear: null, "Kitchen", State: null, links, Notes: null, Target: null, Version: 1, _now, FinishedAt: null, _now, Sequence: 1, branches);

    private Result<ProjectChanged> Change(ProjectAttachedRow row, ProjectEdit edit) => ProjectDecisions.Change(_command, row.Id, row, edit, seenVersion: 1);

    private static void RefusedOn(string field, Error error)
    {
        Assert.Equal(SindriErrors.ProjectInvalid.Code, error.Code);
        Assert.StartsWith(field + ":", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_tree_link_is_stored_as_a_typed_branch_and_leaves_the_links()
    {
        var attached = Attach(Repo, Tree).Value;

        Assert.Equal([Repo], attached.Links);
        Assert.Equal([Branch("feat/login-form")], attached.Branches);
    }

    [Fact]
    public void A_branch_search_link_is_stored_as_a_typed_prefix_and_leaves_the_links()
    {
        var attached = Attach(Repo, Search).Value;

        Assert.Equal([Repo], attached.Links);
        Assert.Equal([Branch("fix/", prefix: true)], attached.Branches);
    }

    [Fact]
    public void A_branch_search_for_a_prefix_git_would_not_take_stays_a_link_and_is_refused_for_its_query() =>
        RefusedOn("links", Attach("https://github.com/acme/api/branches/all?query=has%20space").Error);

    [Fact]
    public void Every_other_link_with_a_query_is_refused()
    {
        RefusedOn("links", Attach("https://github.com/acme/api/branches/all?query=feat&x=1").Error);
        RefusedOn("links", Attach("https://example.com/branches/all?query=feat").Error);
        RefusedOn("links", Attach("https://github.com/acme/api/pulls?query=feat").Error);
    }

    [Fact]
    public void A_change_that_sends_a_tree_link_adds_its_branch_to_the_typed_ones_the_project_has()
    {
        var changed = Change(Row([Repo], [Branch("fix/x")]), new ProjectEdit(Links: [Repo, Tree])).Value;

        Assert.Equal([Repo], changed.Links);
        Assert.Equal([Branch("fix/x"), Branch("feat/login-form")], changed.Branches);
    }

    [Fact]
    public void A_change_that_sends_typed_branches_and_a_branch_search_link_keeps_both()
    {
        var changed = Change(Row([Repo], [Branch("old")]), new ProjectEdit(Links: [Search], Branches: [Branch("new")])).Value;

        Assert.Equal([Branch("new"), Branch("fix/", prefix: true)], changed.Branches);
    }

    [Fact]
    public void A_tree_link_of_a_branch_the_project_already_names_is_stored_once()
    {
        var changed = Change(Row([Repo], [Branch("feat/login-form")]), new ProjectEdit(Links: [Repo, Tree])).Value;

        Assert.Equal([Branch("feat/login-form")], changed.Branches);
    }

    [Fact]
    public void A_change_that_sends_no_links_leaves_the_typed_branches_as_they_are() =>
        Assert.Null(Change(Row([Repo, Tree], [Branch("fix/x")]), new ProjectEdit(Notes: "n")).Value.Branches);

    private static ReviewPull Pull(int number, string? head, string repo = "acme/api") =>
        new(repo, number, "PR " + number.ToString(System.Globalization.CultureInfo.InvariantCulture), "sam", Draft: false, _now.AddDays(-5), _now.AddDays(-1), "abc", [], [], ReviewersRead: true, [], "https://github.com/" + repo + "/pull/" + number.ToString(System.Globalization.CultureInfo.InvariantCulture), Mergeable: null, HeadRef: head);

    private static ProjectTruthInputs Inputs(ProjectSources sources, IReadOnlyList<ReviewPull> pulls, IReadOnlyList<ProjectTruthItem> items) =>
        new(sources, new ProjectTruthFacts(pulls, new Dictionary<string, ReviewSummary>(StringComparer.Ordinal), items, [], Owner: null), _now);

    [Fact]
    public void A_named_items_own_pr_counts_even_in_a_repo_the_project_does_not_name_and_an_unnamed_items_pr_does_not()
    {
        var sources = ProjectTruths.SourcesOf([], [], [], typedBranches: null, [Item]);
        ProjectTruthItem[] items =
        [
            new("acme/web", Done: false, ["https://github.com/acme/web/pull/7"], ItemId.From(Item)),
            new("acme/web", Done: false, ["https://github.com/acme/web/pull/8"], ItemId.From("ITM-fedcba9876543210fedcba9876543210")),
        ];

        var truth = ProjectTruths.Build(Inputs(sources, [Pull(7, "x", "acme/web"), Pull(8, "y", "acme/web")], items));

        Assert.Equal([7], truth.OpenPrs.Select(static p => p.Number));
    }

    [Fact]
    public void A_row_stored_with_a_tree_link_still_counts_its_branch_and_a_different_typed_branch_counts_too()
    {
        var sources = ProjectTruths.SourcesOf([Tree], [], [], [Branch("fix/crash")], typedItems: null);

        var truth = ProjectTruths.Build(Inputs(sources, [Pull(1, "feat/login-form"), Pull(2, "fix/crash"), Pull(3, "other")], []));

        Assert.Equal([1, 2], truth.OpenPrs.Select(static p => p.Number).Order());
    }
}
