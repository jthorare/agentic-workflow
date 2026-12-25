using System.Text.Json.Nodes;
using Aw.Kernel.Testing;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>#4564 part 2: when an edit empties Branches while Links still hold a GitHub tree or branch-search link, the sheet explains why the branch came back.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetBranchLinkNoteTests
{
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void WithBranch(JsonObject card) =>
        card["branches"] = new JsonArray(new JsonObject { ["repo"] = "acme/api", ["name"] = "feat/x", ["prefix"] = false });

    [Fact]
    public async Task Clearing_branches_while_links_hold_a_tree_link_explains_why_the_branch_came_back()
    {
        _f.Serve(ProjectSheetFixture.Attached, WithBranch);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = string.Empty;
        sheet.EditLinks = "https://github.com/acme/api/tree/feat/x";

        await sheet.Save(Token);

        Assert.Equal("acme/api:feat/x comes from the link https://github.com/acme/api/tree/feat/x", sheet.Note);
    }

    [Fact]
    public async Task Clearing_branches_while_links_hold_a_branch_search_explains_the_prefix()
    {
        _f.Serve(ProjectSheetFixture.Attached, WithBranch);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = string.Empty;
        sheet.EditLinks = "https://github.com/acme/api/branches/all?query=feat/";

        await sheet.Save(Token);

        Assert.Equal("acme/api:feat/* comes from the link https://github.com/acme/api/branches/all?query=feat/", sheet.Note);
    }

    [Fact]
    public async Task Clearing_branches_with_only_plain_links_shows_no_note()
    {
        _f.Serve(ProjectSheetFixture.Attached, WithBranch);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = string.Empty;
        sheet.EditLinks = "https://example.com/mobile";

        await sheet.Save(Token);

        Assert.Equal(string.Empty, sheet.Note);
    }

    [Fact]
    public async Task Saving_a_tree_link_without_clearing_branches_shows_no_note()
    {
        _f.Serve(ProjectSheetFixture.Attached, WithBranch);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = "acme/api:feat/x";
        sheet.EditLinks = "https://github.com/acme/api/tree/feat/y";

        await sheet.Save(Token);

        Assert.Equal(string.Empty, sheet.Note);
    }
}
