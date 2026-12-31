using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Projects;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>The led sheet's polish and test gaps (items 5, 6, 8, 10, a and c of #4702).</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectSheetPolishTests
{
    private const string ItemA = "ITM-0123456789abcdef0123456789abcdef";
    private const string ItemB = "ITM-fedcba9876543210fedcba9876543210";
    private const string Shape = "ITM- and 32 hex characters, as copied from the item";
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static void Led(JsonObject card)
    {
        (card["origin"], card["name"], card["version"]) = ("led", "Checkout rewrite", 3);
        card["branches"] = new JsonArray(new JsonObject { ["repo"] = "acme/api", ["name"] = "feat/login", ["prefix"] = false });
        card["items"] = new JsonArray(ItemA, ItemB);
    }

    private async Task<ProjectSheetViewModel> LedSheet(Action<JsonObject>? more = null)
    {
        _f.Serve(ProjectSheetFixture.Led, c =>
        {
            Led(c);
            more?.Invoke(c);
        });
        return await _f.Opened(ProjectSheetFixture.Led, Token);
    }

    [Fact]
    public async Task The_same_items_in_another_order_send_no_item_change()
    {
        var sheet = await LedSheet();
        sheet.BeginEdit();
        sheet.EditItems = ItemB + "\n" + ItemA;

        await sheet.Save(Token);

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.False(sheet.IsEditing);
    }

    [Fact]
    public async Task A_bad_line_in_each_box_shows_both_problems_and_the_item_problem_says_the_id_shape()
    {
        var sheet = await LedSheet();
        sheet.BeginEdit();
        (sheet.EditBranches, sheet.EditItems) = ("feat/login", "ITM-123");

        await sheet.Save(Token);

        var lines = sheet.SaveError.Split('\n');
        Assert.Equal(2, lines.Length);
        Assert.Contains("owner/name:branch", lines[0], StringComparison.Ordinal);
        Assert.Contains("'ITM-123'", lines[1], StringComparison.Ordinal);
        Assert.Contains(Shape, lines[1], StringComparison.Ordinal);
        Assert.Empty(_f.Server.ProjectWrites);
    }

    [Fact]
    public async Task The_items_box_label_says_the_id_shape()
    {
        var sheet = await LedSheet();

        Assert.Contains(Shape, sheet.ItemsLabel, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Edit_notes_on_a_led_sheet_opens_the_sheet_form_and_not_the_row_notes_box()
    {
        var sheet = await LedSheet();
        var row = await _f.Projects.FirstCard(static _ => { }, Token);
        sheet.EditNotesWith(row);

        sheet.EditNotesPressed();

        Assert.Equal((true, false), (sheet.IsEditing, row.IsEditing));
        Assert.Equal("Waiting on the vendor", sheet.EditNotes);
    }

    [Fact]
    public async Task Edit_notes_on_an_attached_sheet_still_opens_the_row_notes_box()
    {
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        var row = await _f.Projects.FirstCard(static _ => { }, Token);
        sheet.EditNotesWith(row);

        sheet.EditNotesPressed();

        Assert.Equal((false, true), (sheet.IsEditing, row.IsEditing));
    }

    [Fact]
    public async Task Edit_notes_while_the_led_form_is_open_keeps_the_typed_text()
    {
        var sheet = await LedSheet();
        sheet.BeginEdit();
        sheet.EditBranches = "acme/api:feat/typed";

        sheet.EditNotesPressed();

        Assert.Equal((true, "acme/api:feat/typed"), (sheet.IsEditing, sheet.EditBranches));
    }

    [Fact]
    public async Task The_read_block_with_links_chips_and_repos_hides_while_the_form_is_open()
    {
        var sheet = await LedSheet();
        var reading = sheet.ShowsReadBlock;
        var said = new List<string?>();
        sheet.PropertyChanged += (_, e) => said.Add(e.PropertyName);

        sheet.BeginEdit();
        var editing = sheet.ShowsReadBlock;
        sheet.CancelEdit();

        Assert.Equal((true, false, true), (reading, editing, sheet.ShowsReadBlock));
        Assert.Contains(nameof(ProjectSheetViewModel.ShowsReadBlock), said, StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_led_card_at_version_0_saves_a_first_branch_from_the_sheet()
    {
        var sheet = await LedSheet(static c =>
        {
            c["version"] = 0;
            _ = c.Remove("branches");
            _ = c.Remove("items");
        });
        sheet.BeginEdit();
        sheet.EditBranches = "acme/api:feat/first";

        await sheet.Save(Token);

        var change = Assert.IsType<ProjectChange>(Assert.Single(_f.Server.ProjectWrites).Body);
        Assert.Equal(0L, change.Version);
        Assert.Equal([new ProjectBranchView("acme/api", "feat/first", Prefix: false)], change.Branches);
        Assert.Null(change.Items);
        Assert.False(sheet.IsEditing);
    }

    [Fact]
    public async Task After_a_save_the_chips_show_the_saved_branches()
    {
        var sheet = await LedSheet();
        _f.Server.OnProjectWritten = (_, _) => _f.Serve(ProjectSheetFixture.Led, c =>
        {
            Led(c);
            c["version"] = 4;
            c["branches"] = new JsonArray(new JsonObject { ["repo"] = "acme/web", ["name"] = "fix/", ["prefix"] = true });
        });
        sheet.BeginEdit();
        sheet.EditBranches = "acme/web:fix/*";

        await sheet.Save(Token);

        Assert.Equal(["acme/web:fix/*", ItemA, ItemB], sheet.Sources.Select(static c => c.Text), StringComparer.Ordinal);
        Assert.Equal((false, true), (sheet.IsEditing, sheet.ShowsReadBlock));
    }

    [Fact]
    public async Task Cancel_on_a_led_form_closes_it_and_makes_no_call()
    {
        var sheet = await LedSheet();
        sheet.BeginEdit();
        (sheet.EditBranches, sheet.EditNotes) = ("acme/api:feat/typed", "typed, not saved");

        sheet.CancelEdit();

        Assert.Empty(_f.Server.ProjectWrites);
        Assert.Equal((false, string.Empty), (sheet.IsEditing, sheet.SaveError));
        Assert.Equal(["acme/api:feat/login", ItemA, ItemB], sheet.Sources.Select(static c => c.Text), StringComparer.Ordinal);
    }
}
