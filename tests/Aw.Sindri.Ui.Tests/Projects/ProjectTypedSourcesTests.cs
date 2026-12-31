using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>#4499 PR 3: the typed branches and items as chips on the project sheet, and as lines in the add form and the sheet's edit form with the CLI's rules (owner/name:branch, a trailing * for a prefix, at most 20 of each).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectTypedSourcesTests
{
    private const string ItemA = "ITM-0123456789abcdef0123456789abcdef";
    private const string ItemB = "ITM-fedcba9876543210fedcba9876543210";
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Typed(JsonObject card)
    {
        card["branches"] = new JsonArray(
            new JsonObject { ["repo"] = "acme/api", ["name"] = "feat/login", ["prefix"] = false },
            new JsonObject { ["repo"] = "acme/api", ["name"] = "fix/", ["prefix"] = true });
        card["items"] = new JsonArray(ItemA);
    }

    private ProjectAddViewModel Add() => new(_f.Server, () => ProjectsFixture.Url);

    [Fact]
    public async Task The_sheet_shows_each_typed_source_as_its_own_chip_in_the_form_the_form_takes()
    {
        _f.Serve(ProjectSheetFixture.Attached, Typed);

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal(["acme/api:feat/login", "acme/api:fix/*", ItemA], sheet.Sources.Select(static c => c.Text), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_card_without_typed_sources_has_no_chips()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Empty(sheet.Sources);
    }

    [Fact]
    public async Task The_edit_form_opens_with_the_typed_lines_and_an_untouched_form_sends_nothing()
    {
        _f.Serve(ProjectSheetFixture.Attached, Typed);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        sheet.BeginEdit();
        await sheet.Save(Token);

        Assert.Equal(("acme/api:feat/login\nacme/api:fix/*", ItemA), (sheet.EditBranches, sheet.EditItems));
        Assert.Empty(_f.Server.ProjectWrites);
    }

    [Fact]
    public async Task An_edited_list_is_sent_whole_and_an_emptied_one_is_sent_empty()
    {
        _f.Serve(ProjectSheetFixture.Attached, Typed);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        (sheet.EditBranches, sheet.EditItems) = ("acme/api:feat/login\n  acme/api:feat/*  \n", string.Empty);

        await sheet.Save(Token);

        var change = Assert.IsType<ProjectChange>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal([new ProjectBranchView("acme/api", "feat/login", Prefix: false), new ProjectBranchView("acme/api", "feat/", Prefix: true)], change.Branches);
        Assert.Empty(change.Items!);
    }

    [Theory]
    [InlineData("feat/login")]
    [InlineData("acme:feat/login")]
    [InlineData("acme/api:")]
    [InlineData(":feat/login")]
    [InlineData("acme/api:feat/*/x")]
    public async Task A_branch_line_that_is_not_owner_name_colon_branch_is_refused_without_a_call(string line)
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = line;

        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Contains("owner/name:branch", sheet.SaveError, StringComparison.Ordinal);
        Assert.True(sheet.IsEditing);
    }

    [Fact]
    public async Task An_item_that_is_not_an_item_id_or_more_than_twenty_of_a_kind_is_refused_without_a_call()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();

        sheet.EditItems = "itm-1";
        await sheet.Save(Token);
        var badItem = sheet.SaveError;
        sheet.EditItems = string.Empty;
        sheet.EditBranches = string.Join('\n', Enumerable.Range(1, 21).Select(static n => "acme/api:feat/" + n.ToString(System.Globalization.CultureInfo.InvariantCulture)));
        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Contains("ITM-", badItem, StringComparison.Ordinal);
        Assert.Contains("20", sheet.SaveError, StringComparison.Ordinal);
    }

    [Fact]
    public void A_typed_branch_goes_over_the_wire_as_repo_name_and_prefix()
    {
        var change = new ProjectChange(1, Branches: [new ProjectBranchView("acme/api", "fix/", Prefix: true)]);

        var json = JsonNode.Parse(Encoding.UTF8.GetString(AwJson.Serialize(change, SindriApiClient.Json)))!;

        Assert.Equal("""{"repo":"acme/api","name":"fix/","prefix":true}""", json["branches"]![0]!.ToJsonString());
    }

    [Fact]
    public async Task A_branch_typed_twice_that_the_card_holds_once_sends_no_branch_change()
    {
        _f.Serve(ProjectSheetFixture.Attached, Typed);
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = "acme/api:feat/login\nACME/API:feat/login\nacme/api:fix/*";

        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
    }

    [Fact]
    public async Task A_bad_branch_line_marks_the_branches_box_and_a_bad_item_line_marks_the_items_box_until_the_text_changes()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = "feat/login";

        await sheet.Save(Token);
        var marked = (sheet.BranchesInvalid, sheet.ItemsInvalid);
        sheet.EditBranches = "acme/api:feat/login";
        sheet.EditItems = "itm-1";
        await sheet.Save(Token);

        Assert.Equal((true, false), marked);
        Assert.Equal((false, true), (sheet.BranchesInvalid, sheet.ItemsInvalid));
        sheet.EditItems = ItemA;
        Assert.False(sheet.ItemsInvalid);
    }

    [Fact]
    public async Task Fixing_the_marked_box_takes_its_refusal_away_with_the_outline()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditBranches = "feat/login";
        await sheet.Save(Token);
        var branchRefused = sheet.SaveError.Length > 0;
        sheet.EditBranches = "acme/api:feat/login";
        var afterBranchFix = sheet.SaveError;
        sheet.EditItems = "itm-1";
        await sheet.Save(Token);
        var itemRefused = sheet.SaveError.Length > 0;

        sheet.EditItems = ItemA;

        Assert.Equal((true, string.Empty, true, string.Empty), (branchRefused, afterBranchFix, itemRefused, sheet.SaveError));
    }

    [Fact]
    public async Task A_server_refusal_stays_when_a_box_is_edited()
    {
        _f.Server.ProjectWriteAnswer = RouteAnswer.Problem(HttpStatusCode.BadRequest, "SND-PROJECT-004", "links: more than 10 links");
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        sheet.EditTarget = "2026-02-01";
        await sheet.Save(Token);

        sheet.EditBranches = "acme/api:feat/login";
        sheet.EditItems = ItemA;

        Assert.Contains("SND-PROJECT-004", sheet.SaveError, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Add_sends_the_typed_lines_as_lists_and_leaves_empty_ones_out()
    {
        var add = Add();
        (add.Name, add.Branches, add.Items) = ("Kitchen", "acme/api:feat/login\nacme/api:feat/*\n\n", ItemA + "\n" + ItemB);

        await add.Save(Token);

        var sent = Assert.IsType<ProjectAttach>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal([new ProjectBranchView("acme/api", "feat/login", Prefix: false), new ProjectBranchView("acme/api", "feat/", Prefix: true)], sent.Branches);
        Assert.Equal([ItemA, ItemB], sent.Items);
    }

    [Fact]
    public async Task Add_without_typed_lines_sends_neither_list()
    {
        var add = Add();
        add.Name = "Kitchen";

        await add.Save(Token);

        var sent = Assert.IsType<ProjectAttach>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal((null, null), (sent.Branches, sent.Items));
    }

    [Fact]
    public async Task Add_with_a_bad_line_is_refused_without_a_call_and_keeps_the_fields()
    {
        var add = Add();
        (add.Name, add.Branches) = ("Kitchen", "nonsense");

        await add.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Contains("owner/name:branch", add.SaveError, StringComparison.Ordinal);
        Assert.Equal(("Kitchen", "nonsense"), (add.Name, add.Branches));
    }

    [Fact]
    public async Task Twenty_distinct_branches_or_items_plus_a_duplicate_pass_client_validation()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        sheet.BeginEdit();
        var twentyBranches = Enumerable.Range(1, 20).Select(static n => "acme/api:feat/" + n.ToString(System.Globalization.CultureInfo.InvariantCulture));
        var twentyItems = Enumerable.Range(1, 20).Select(static n => "ITM-" + n.ToString("x32", System.Globalization.CultureInfo.InvariantCulture));
        sheet.EditBranches = string.Join('\n', twentyBranches.Append("ACME/API:feat/1"));
        sheet.EditItems = string.Join('\n', twentyItems.Append("ITM-" + 1.ToString("x32", System.Globalization.CultureInfo.InvariantCulture)));

        await sheet.Save(Token);

        var change = Assert.IsType<ProjectChange>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal((20, 20), (change.Branches!.Count, change.Items!.Count));
    }
}
