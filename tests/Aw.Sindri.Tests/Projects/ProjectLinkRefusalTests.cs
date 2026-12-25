using Aw.Kernel;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Projects;
using Aw.Sindri.Core.Projects.Sources;

namespace Aw.Sindri.Tests.Projects;

/// <summary>#4563 and #4564 part 1: a refused branch search names its fix, and the 20-branch cap counts what would be stored.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectLinkRefusalTests
{
    private const string BadSearch = "https://github.com/acme/api/branches/all?query=has%20space";
    private static readonly DateTimeOffset _now = new(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
    private readonly CommandId _command = new SequentialIdGenerator().New<CommandId>();

    private static BranchSource Branch(string name) => new("acme/api", name, IsPrefix: false);

    private static BranchSource[] Branches(int count) => [.. Enumerable.Range(1, count).Select(static n => Branch("feat/b" + n.ToString(System.Globalization.CultureInfo.InvariantCulture)))];

    private static string[] Items(int count) => [.. Enumerable.Range(1, count).Select(static n => "ITM-" + n.ToString("x32", System.Globalization.CultureInfo.InvariantCulture))];

    private static string TreeOf(string name) => "https://github.com/acme/api/tree/" + name;

    private Result<ProjectAttached> Attach(IReadOnlyList<string> links, IReadOnlyList<BranchSource>? branches = null) =>
        ProjectDecisions.Attach(_command, ProjectRows.HandMadeId, new ProjectDraft(Name: "Kitchen", Links: links, Branches: branches), [], led: false);

    private Result<ProjectChanged> Change(ProjectEdit edit, IReadOnlyList<BranchSource>? held = null) =>
        ProjectDecisions.Change(_command, ProjectRows.HandMadeId, new ProjectAttachedRow(ProjectRows.HandMadeId, Linear: null, "Kitchen", State: null, Links: [], Notes: null, Target: null, Version: 1, _now, FinishedAt: null, _now, Sequence: 1, held), edit, seenVersion: 1);

    private static void NamesTheFix(Error error)
    {
        Assert.Equal(SindriErrors.ProjectInvalid.Code, error.Code);
        Assert.Contains($"'{BadSearch}' is a branch search whose prefix isn't a valid branch name: remove it or retype it as owner/name:prefix* in Branches", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_branch_search_with_a_bad_prefix_is_refused_with_the_fix_on_attach() => NamesTheFix(Attach([BadSearch]).Error);

    [Fact]
    public void A_branch_search_with_a_bad_prefix_is_refused_with_the_fix_on_change() => NamesTheFix(Change(new ProjectEdit(Links: [BadSearch])).Error);

    [Fact]
    public void Another_query_link_keeps_the_plain_query_message()
    {
        var error = Attach(["https://github.com/acme/api/pulls?query=feat"]).Error;

        Assert.Contains("has a query or fragment (links are plain https urls)", error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("branch search", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_project_at_20_branches_that_resends_a_tree_link_for_one_of_them_stores_20_on_change()
    {
        var held = Branches(20);

        var changed = Change(new ProjectEdit(Links: [TreeOf("feat/b3")]), held).Value;

        Assert.Equal(20, changed.Branches!.Count);
    }

    [Fact]
    public void A_draft_with_20_branches_and_a_tree_link_for_one_of_them_stores_20_on_attach()
    {
        var attached = Attach([TreeOf("feat/b3")], Branches(20)).Value;

        Assert.Equal(20, attached.Branches!.Count);
    }

    [Fact]
    public void A_21st_distinct_branch_from_a_link_is_still_refused()
    {
        var error = Change(new ProjectEdit(Links: [TreeOf("feat/new")]), Branches(20)).Error;

        Assert.StartsWith("branches:", error.Message, StringComparison.Ordinal);
        Assert.Contains("21 entries (at most 20)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_draft_with_20_items_and_a_duplicate_stores_20_on_attach()
    {
        var twenty = Items(20);
        string[] withDuplicate = [.. twenty, " " + twenty[2] + " "];

        var attached = ProjectDecisions.Attach(_command, ProjectRows.HandMadeId, new ProjectDraft(Name: "Kitchen", Items: withDuplicate), [], led: false).Value;

        Assert.Equal(20, attached.Items!.Count);
    }

    [Fact]
    public void A_change_with_20_items_and_a_duplicate_stores_20()
    {
        var twenty = Items(20);
        string[] withDuplicate = [.. twenty, twenty[0]];

        var changed = Change(new ProjectEdit(Items: withDuplicate)).Value;

        Assert.Equal(20, changed.Items!.Count);
    }

    [Fact]
    public void A_led_notes_change_with_20_items_and_a_duplicate_stores_20()
    {
        var twenty = Items(20);
        string[] withDuplicate = [.. twenty, twenty[0]];

        var noted = ProjectDecisions.LedNotes(_command, ProjectRows.LinearKey, current: null, new ProjectEdit(Items: withDuplicate), seenVersion: 0).Value;

        Assert.Equal(20, noted.Items!.Count);
    }

    [Fact]
    public void A_21st_distinct_item_is_still_refused()
    {
        var error = Change(new ProjectEdit(Items: Items(21))).Error;

        Assert.StartsWith("items:", error.Message, StringComparison.Ordinal);
        Assert.Contains("21 entries (at most 20)", error.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void RefilledFromLinks_names_valid_tree_and_search_links_deduped_and_skips_invalid_refs()
    {
        var edit = new ProjectEdit(
            Links:
            [
                "https://github.com/acme/api/tree/feat/x",
                "https://github.com/ACME/API/tree/feat/x",
                "https://github.com/acme/api/branches/all?query=fix/",
                "https://github.com/acme/api/tree/bad..name",
                "https://example.com/docs",
            ],
            Branches: []);

        var moved = ProjectDecisions.RefilledFromLinks(project: null, edit);

        Assert.Equal(
            [
                new ProjectBranchFromLink("acme/api:feat/x", "https://github.com/acme/api/tree/feat/x"),
                new ProjectBranchFromLink("acme/api:fix/*", "https://github.com/acme/api/branches/all?query=fix/"),
            ],
            moved);
    }

    [Fact]
    public void RefilledFromLinks_finds_an_unchanged_tree_link_stored_on_the_project_and_returns_null_when_branches_not_cleared()
    {
        var row = new ProjectAttachedRow(ProjectRows.HandMadeId, Linear: null, "Kitchen", State: null, Links: [TreeOf("feat/x")], Notes: null, Target: null, Version: 1, _now, FinishedAt: null, _now, Sequence: 1, [Branch("feat/x")]);

        var moved = ProjectDecisions.RefilledFromLinks(row, new ProjectEdit(Branches: []));
        var notCleared = ProjectDecisions.RefilledFromLinks(row, new ProjectEdit(Links: [TreeOf("feat/x")], Branches: [Branch("feat/x")]));

        Assert.Equal([new ProjectBranchFromLink("acme/api:feat/x", TreeOf("feat/x"))], moved);
        Assert.Null(notCleared);
    }
}
