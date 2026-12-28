using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Canvases;

/// <summary>Canvas events (W39, #6098): registered in the event catalog and projected publicly with board and card ids only.</summary>
[Lane(TestLane.Unit)]
public sealed class CanvasEventsTests
{
    private readonly SliceHarness _h = new();

    [Fact]
    public void Canvas_published_projects_board_and_card_only()
    {
        var board = BoardId.From("brd-1");
        var card = BoardCardId.From("crd-1");
        var payload = new CanvasPublished(CanvasId.New(_h.Ids), board, card, Version: 2, new string('a', 64));

        var entry = _h.Events.Entry(EventTypes.CanvasPublished, payload, "canvas.published:test:v2");
        var row = new LedgerEvent(Sequence: 1, Epoch: 1, entry.Envelope, entry.IdempotencyKey, entry.Item);
        var shown = PublicEvents.For(row, SliceHarness.Json, new PassThroughScrubber(), includeNonPublic: false).Value!;

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(board.Value, shown.Payload.GetProperty("board").GetString());
        Assert.Equal(card.Value, shown.Payload.GetProperty("card").GetString());
        Assert.False(shown.Payload.TryGetProperty("contentHash", out _));
    }

    [Fact]
    public void Canvas_removed_projects_board_and_null_card()
    {
        var board = BoardId.From("brd-1");
        var payload = new CanvasRemoved(CanvasId.New(_h.Ids), board, Card: null);

        var entry = _h.Events.Entry(EventTypes.CanvasRemoved, payload, "canvas.removed:test");
        var row = new LedgerEvent(Sequence: 1, Epoch: 1, entry.Envelope, entry.IdempotencyKey, entry.Item);
        var shown = PublicEvents.For(row, SliceHarness.Json, new PassThroughScrubber(), includeNonPublic: false).Value!;

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(board.Value, shown.Payload.GetProperty("board").GetString());
        Assert.Equal(JsonValueKind.Null, shown.Payload.GetProperty("card").ValueKind);
    }
}
