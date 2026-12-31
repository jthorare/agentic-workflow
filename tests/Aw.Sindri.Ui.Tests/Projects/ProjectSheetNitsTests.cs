using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>Small follow-ups on the project sheet's edit form (#4579, #4575, and items 4, 7 and 11 of #4702).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetNitsTests
{
    private const string ItemA = "ITM-0123456789abcdef0123456789abcdef";
    private const string ItemB = "ITM-fedcba9876543210fedcba9876543210";
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Led(JsonObject card)
    {
        (card["origin"], card["name"], card["version"]) = ("led", "Checkout rewrite", 3);
        card["branches"] = new JsonArray(
            new JsonObject { ["repo"] = "acme/api", ["name"] = "feat/login", ["prefix"] = false },
            new JsonObject { ["repo"] = "acme/web", ["name"] = "fix/", ["prefix"] = true });
        card["items"] = new JsonArray(ItemA);
    }

    private async Task<ProjectSheetViewModel> LedSheet(Action<JsonObject>? more = null)
    {
        _f.Serve(ProjectSheetFixture.Led, c =>
        {
            Led(c);
            more?.Invoke(c);
        });
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        sheet.BeginEdit();
        return sheet;
    }

    [Fact]
    public async Task The_same_branches_in_another_order_send_no_branch_change()
    {
        var sheet = await LedSheet();
        sheet.EditBranches = "acme/web:fix/*\nacme/api:feat/login";

        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.False(sheet.IsEditing);
    }

    [Fact]
    public async Task An_item_typed_twice_is_sent_once_and_a_doubled_item_the_card_holds_once_sends_nothing()
    {
        var sheet = await LedSheet();
        sheet.EditItems = ItemA + "\n" + ItemA;
        await sheet.Save(Token);
        var untouched = _f.Server.ProjectWrites.Count;
        sheet.BeginEdit();
        sheet.EditItems = ItemA + "\n" + ItemB + "\n" + ItemA;

        await sheet.Save(Token);

        Assert.Equal(0, untouched);
        Assert.Equal([ItemA, ItemB], Assert.IsType<ProjectChange>(Assert.Single(_f.Server.ProjectWrites).Body).Items);
    }

    [Fact]
    public async Task A_bad_line_in_each_box_outlines_both_boxes()
    {
        var sheet = await LedSheet();
        (sheet.EditBranches, sheet.EditItems) = ("feat/login", "itm-1");

        await sheet.Save(Token);

        Assert.Equal((true, true), (sheet.BranchesInvalid, sheet.ItemsInvalid));
        Assert.Empty(_f.Server.ProjectWrites);
    }

    [Theory]
    [InlineData("branches", true, false)]
    [InlineData("items", false, true)]
    [InlineData("links", false, false)]
    public async Task A_server_refusal_that_names_a_box_outlines_it_until_the_text_changes(string field, bool branches, bool items)
    {
        var sheet = await LedSheet();
        _f.Server.ProjectWriteAnswer = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-PROJECT-004", field + ": 21 entries (at most 20)");
        (sheet.EditBranches, sheet.EditItems) = ("acme/api:feat/other", ItemB);

        await sheet.Save(Token);

        Assert.Equal((branches, items), (sheet.BranchesInvalid, sheet.ItemsInvalid));
        Assert.NotEmpty(sheet.SaveError);
        sheet.EditBranches = "acme/api:feat/again";
        sheet.EditItems = ItemA;
        Assert.Equal((false, false), (sheet.BranchesInvalid, sheet.ItemsInvalid));
        Assert.Equal(branches || items, sheet.SaveError.Length == 0); // a refusal that names no typed box stays up while those boxes change
    }

    [Theory]
    [InlineData("attached")]
    [InlineData("handMade")]
    public async Task An_untouched_form_of_an_owned_project_closes_without_a_call(string origin)
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["origin"] = origin);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();

        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Equal((false, string.Empty), (sheet.IsEditing, sheet.SaveError));
    }

    [Fact]
    public async Task A_stored_note_with_spaces_around_it_sends_no_notes_write_from_an_untouched_form()
    {
        var sheet = await LedSheet(c => c["notes"] = "  Waiting on the vendor \n");

        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
    }

    [Fact]
    public async Task Hide_does_nothing_while_the_form_is_open()
    {
        var sheet = await LedSheet();
        sheet.EditNotes = "typed, not saved yet";

        await sheet.Hide(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Equal((true, "typed, not saved yet"), (sheet.IsEditing, sheet.EditNotes));
    }
}
