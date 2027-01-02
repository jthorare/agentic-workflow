using System.Net;
using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Api.Projects;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>#4509 PR 2: the sheet of a Linear project the owner leads takes typed branches and work items (and the notes) through the same edit form an owned project has, and sends nothing a led project refuses.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectLedSheetTests
{
    private const string ItemA = "ITM-0123456789abcdef0123456789abcdef";
    private const string ItemB = "ITM-fedcba9876543210fedcba9876543210";
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Led(JsonObject card)
    {
        (card["origin"], card["name"], card["version"]) = ("led", "Checkout rewrite", 3);
        card["branches"] = new JsonArray(new JsonObject { ["repo"] = "acme/api", ["name"] = "feat/login", ["prefix"] = false });
        card["items"] = new JsonArray(ItemA);
    }

    private ProjectChange OnlyChange()
    {
        var (route, body) = Assert.Single(_f.Server.ProjectWrites);
        Assert.Equal(ProjectRoutes.Change(ProjectSheetFixture.Led), route);
        return Assert.IsType<ProjectChange>(body);
    }

    [Theory]
    [InlineData("led", false, true, true)]
    [InlineData("attached", false, true, false)]
    [InlineData("handMade", false, true, false)]
    [InlineData("led", true, false, false)]
    public async Task A_led_card_on_the_page_takes_typed_sources_like_an_owned_one_and_only_it_points_at_Linear(string origin, bool hidden, bool sources, bool inLinear)
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["origin"] = origin, one => one["hidden"] = hidden);

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal((sources, inLinear), (sheet.CanEditSources, sheet.EditsInLinear));
    }

    [Fact]
    public async Task A_led_sheet_draws_its_typed_sources_as_chips_under_its_Linear_link()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);

        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);

        Assert.Equal(["acme/api:feat/login", ItemA], sheet.Sources.Select(static c => c.Text), StringComparer.Ordinal);
        Assert.Equal(Labels.OpenIn("Linear"), sheet.Links[0].Text);
        Assert.Equal((null, true, false), (sheet.OriginChip, sheet.CanHide, sheet.CanRemove));
    }

    [Fact]
    public async Task A_led_row_on_the_page_keeps_its_typed_sources_and_reads_as_it_did_without_them()
    {
        var projects = new ProjectsFixture();

        var card = await projects.FirstCard(c =>
        {
            c["branches"] = new JsonArray(new JsonObject { ["repo"] = "acme/api", ["name"] = "fix/", ["prefix"] = true });
            c["items"] = new JsonArray(ItemA);
        }, Token);

        Assert.Equal([new ProjectBranchView("acme/api", "fix/", Prefix: true)], card.Card.Branches);
        Assert.Equal([ItemA], card.Card.Items);
        Assert.Equal(("Checkout rewrite", "Checkout rewrite, In progress, at risk, 12 open issues"), (card.Name, card.AccessibleName));
    }

    [Fact]
    public async Task A_led_sheet_opens_the_form_with_its_typed_lines_and_notes_and_offers_no_link_target_or_name_field()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);

        sheet.BeginEdit();

        Assert.True(sheet.IsEditing);
        Assert.Equal(("acme/api:feat/login", ItemA, "Waiting on the vendor"), (sheet.EditBranches, sheet.EditItems, sheet.EditNotes));
        Assert.Equal((false, false, false, false), (sheet.CanEdit, sheet.CanEditName, sheet.CanSetState, sheet.CanRemove));
    }

    [Fact]
    public async Task The_led_form_says_that_everything_else_is_edited_in_Linear()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);

        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);

        Assert.Equal(Labels.ProjectLedEditInLinear, sheet.EditInLinearText);
        Assert.Contains("in Linear", sheet.EditInLinearText, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Saving_a_led_sheet_sends_the_branches_and_items_with_the_version_and_no_field_a_led_project_refuses()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        sheet.BeginEdit();
        (sheet.EditBranches, sheet.EditItems) = ("acme/api:feat/login\nacme/web:fix/*", ItemA + "\n" + ItemB);
        (sheet.EditName, sheet.EditTarget, sheet.EditLinks) = ("Another name", "2027-01-01", "https://example.com/other");   // fields the led form does not draw

        await sheet.Save(Token);

        var change = OnlyChange();
        Assert.Equal([new ProjectBranchView("acme/api", "feat/login", Prefix: false), new ProjectBranchView("acme/web", "fix/", Prefix: true)], change.Branches);
        Assert.Equal([ItemA, ItemB], change.Items);
        Assert.Equal((3L, null, null, false, null, null, false), (change.Version, change.Name, change.State, change.ClearState, change.Links, change.Target, change.ClearTarget));
        Assert.Equal((null, false), (change.Notes, change.ClearNotes));
        Assert.Equal((false, "Checkout rewrite saved"), (sheet.IsEditing, sheet.Announcement));
    }

    [Fact]
    public async Task An_emptied_led_list_is_sent_empty_and_the_other_list_is_left_out()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        sheet.BeginEdit();
        sheet.EditItems = string.Empty;

        await sheet.Save(Token);

        var change = OnlyChange();
        Assert.Null(change.Branches);
        Assert.Empty(change.Items!);
    }

    [Fact]
    public async Task The_led_form_saves_its_notes_with_the_typed_sources_in_one_change()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        sheet.BeginEdit();
        (sheet.EditNotes, sheet.EditBranches) = ("Vendor answered", string.Empty);

        await sheet.Save(Token);

        var change = OnlyChange();
        Assert.Equal(("Vendor answered", false), (change.Notes, change.ClearNotes));
        Assert.Empty(change.Branches!);
        Assert.Null(change.Items);
    }

    [Fact]
    public async Task An_untouched_led_form_closes_without_a_call()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        sheet.BeginEdit();

        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Equal((false, string.Empty), (sheet.IsEditing, sheet.SaveError));
    }

    [Fact]
    public async Task A_bad_branch_line_on_a_led_sheet_is_refused_without_a_call()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        sheet.BeginEdit();
        sheet.EditBranches = "feat/login";

        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Contains("owner/name:branch", sheet.SaveError, StringComparison.Ordinal);
        Assert.Equal((true, true), (sheet.IsEditing, sheet.BranchesInvalid));
    }

    [Fact]
    public async Task A_refused_led_save_stays_under_the_button_with_the_form_open()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        _f.Server.ProjectWriteAnswer = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-PROJECT-004", "branches: more than 20 branches");
        sheet.BeginEdit();
        sheet.EditBranches = "acme/api:feat/other";

        await sheet.Save(Token);

        Assert.Contains("SND-PROJECT-004", sheet.SaveError, StringComparison.Ordinal);
        Assert.Equal((true, false, "acme/api:feat/other"), (sheet.IsEditing, sheet.IsConflict, sheet.EditBranches));
    }

    [Fact]
    public async Task A_led_save_on_a_stale_version_offers_Reload()
    {
        _f.Serve(ProjectSheetFixture.Led, Led);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);
        _f.Server.ProjectWriteAnswer = RouteAnswer.Problem(HttpStatusCode.Conflict, "SND-PROJECT-409", "the project changed");
        sheet.BeginEdit();
        sheet.EditItems = ItemB;

        await sheet.Save(Token);

        Assert.Equal((true, Labels.ProjectChangedElsewhere), (sheet.IsConflict, sheet.SaveError));
    }

    [Fact]
    public async Task A_hidden_led_project_opens_no_form()
    {
        _f.Serve(ProjectSheetFixture.Led, Led, one => one["hidden"] = true);
        var sheet = await _f.Opened(ProjectSheetFixture.Led, Token);

        sheet.BeginEdit();

        Assert.False(sheet.IsEditing);
    }

    [Fact]
    public async Task An_owned_sheet_still_sends_its_links_and_target()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        (sheet.EditTarget, sheet.EditLinks) = ("2026-02-01", "https://a.example/x");

        await sheet.Save(Token);

        var change = Assert.IsType<ProjectChange>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal("2026-02-01", change.Target);
        Assert.Equal(["https://a.example/x"], change.Links);
        Assert.Equal((true, false), (sheet.CanEdit, sheet.EditsInLinear));
    }
}
