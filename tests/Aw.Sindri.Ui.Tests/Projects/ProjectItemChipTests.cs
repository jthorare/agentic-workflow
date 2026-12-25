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
    public async Task Refresh_keeps_cached_item_titles_without_flashing_or_refetching()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["items"] = new JsonArray(A.NewItem));
        var sheet = await _f.Opened(ProjectSheetFixture.Attached, Token);
        var sawRawId = false;
        sheet.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(ProjectSheetViewModel.Sources), StringComparison.Ordinal)
                && sheet.Sources.Any(c => string.Equals(c.Text, A.NewItem, StringComparison.Ordinal)))
            {
                sawRawId = true;
            }
        };

        await sheet.Refresh(ProjectsFixture.Url, Token);

        Assert.False(sawRawId);
        Assert.Equal(1, _f.Server.ItemCalls);
        Assert.Equal([new ProjectSourceChip("Try the queue", Tooltip: A.NewItem)], sheet.Sources);
    }

    [Fact]
    public async Task A_hanging_item_lookup_does_not_stall_review_settings()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["items"] = new JsonArray(A.NewItem));
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.ItemGates[A.NewItem] = gate;

        var opening = _f.Opened(ProjectSheetFixture.Attached, Token);

        Assert.Contains(ProjectSheetFixture.Attached, _f.Server.ReviewSettingsReads, StringComparer.Ordinal);
        gate.SetResult();
        _ = await opening;
    }

    [Fact]
    public async Task Switching_projects_cancels_the_in_flight_item_lookup_and_drops_the_stale_title()
    {
        _f.Serve(ProjectSheetFixture.Attached, c => c["items"] = new JsonArray(A.NewItem));
        _f.Serve(ProjectSheetFixture.Led, c => c["origin"] = "led");
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        _f.Server.ItemGates[A.NewItem] = gate;

        var first = _f.Opened(ProjectSheetFixture.Attached, Token);
        _ = await _f.Opened(ProjectSheetFixture.Led, Token);
        _ = await first;   // cancelled by the newer Open without releasing the gate

        Assert.Equal(ProjectSheetFixture.Led, _f.Sheet.Id);
        Assert.Empty(_f.Sheet.Sources);
    }
}
