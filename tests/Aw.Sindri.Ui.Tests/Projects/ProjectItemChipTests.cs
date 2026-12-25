using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Tests.Projects;

/// <summary>#4569: an item chip on the project sheet shows the item's title with its ITM- id as tooltip, and falls back to the bare id when not found.</summary>
[Lane(TestLane.Unit)]
public sealed class ProjectItemChipTests
{
    private const string MissingItem = "ITM-0123456789abcdef0123456789abcdef";
    private readonly ProjectSheetFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task An_item_chip_shows_the_items_title_with_its_id_as_tooltip()
    {
        _f.Serve(ProjectSheetFixture.Attached, c =>
        {
            c["branches"] = new JsonArray(new JsonObject { ["repo"] = "acme/api", ["name"] = "feat/login", ["prefix"] = false });
            c["items"] = new JsonArray(A.NewItem);
        });

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal([new ProjectSourceChip("acme/api:feat/login"), new ProjectSourceChip("Try the queue", Tooltip: A.NewItem)], sheet.Sources);
    }

    [Fact]
    public async Task An_item_that_cannot_be_found_shows_its_bare_id_without_a_tooltip()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["items"] = new JsonArray(MissingItem));

        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal([new ProjectSourceChip(MissingItem)], sheet.Sources);
    }

    [Fact]
    public async Task A_card_with_no_items_makes_no_item_calls()
    {
        _f.Serve(ProjectSheetFixture.Attached, c =>
            c["branches"] = new JsonArray(new JsonObject { ["repo"] = "acme/api", ["name"] = "feat/login", ["prefix"] = false }));

        _ = await _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Equal(0, _f.Server.ItemCalls);
    }

    [Fact]
    public async Task Switching_projects_while_an_item_lookup_is_in_flight_drops_the_stale_title()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["items"] = new JsonArray(A.NewItem));
        _f.Serve(ProjectSheetFixture.Led, c => c["origin"] = "led");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.ItemGates[A.NewItem] = gate;

        var first = _f.Opened(ProjectSheetFixture.Attached, Token);
        _ = await _f.Opened(ProjectSheetFixture.Led, Token);
        gate.SetResult();
        _ = await first;

        Assert.Equal(ProjectSheetFixture.Led, _f.Sheet.Id);
        Assert.Empty(_f.Sheet.Sources);
    }
}
