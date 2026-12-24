using System.Text.Json;
using Aw.Kernel.Ids;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Events;

/// <summary>
/// Verifies <see cref="PublicEvents.For"/> produces non-null <see cref="BoardEventPublic"/> and <see cref="HomeEventPublic"/>
/// payloads under <c language="text">RespectRequiredConstructorParameters = true</c> even when an event only names a subset
/// of the public record's optional properties.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class BoardAndHomePublicEventsTests
{
    private readonly SliceHarness _h = new();

    [Fact]
    public void Board_card_moved_deserializes_with_card_and_null_board()
    {
        var cardId = BoardCardId.From("crd-moved-1");
        var payload = new BoardCardMoved(cardId, "In Progress", Version: 2);
        var shown = Project(EventTypes.BoardCardMoved, payload);

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(JsonValueKind.Null, shown.Payload.GetProperty("board").ValueKind);
        Assert.Equal(cardId.Value, shown.Payload.GetProperty("card").GetString());
    }

    [Fact]
    public void Board_created_deserializes_with_board_and_null_card()
    {
        var boardId = BoardId.From("brd-created-1");
        var payload = new BoardCreated(boardId, "Bugs", ["To Do", "In Progress", "Done"], Repo: "acme/app");
        var shown = Project(EventTypes.BoardCreated, payload);

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(boardId.Value, shown.Payload.GetProperty("board").GetString());
        Assert.Equal(JsonValueKind.Null, shown.Payload.GetProperty("card").ValueKind);
    }

    [Fact]
    public void Board_card_updated_deserializes_with_card_and_null_board_without_leaking_title()
    {
        var cardId = BoardCardId.From("crd-updated-1");
        var payload = new BoardCardUpdated(cardId, "Private title", "ENG-42", Version: 3);
        var shown = Project(EventTypes.BoardCardUpdated, payload);

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(JsonValueKind.Null, shown.Payload.GetProperty("board").ValueKind);
        Assert.Equal(cardId.Value, shown.Payload.GetProperty("card").GetString());
        Assert.False(shown.Payload.TryGetProperty("title", out _));
    }

    [Fact]
    public void Board_binding_saved_deserializes_with_board_and_null_card()
    {
        var boardId = BoardId.From("brd-binding-1");
        var payload = new BoardBindingSaved(
            BoardBindingId.From("bnd_0123456789abcdef"),
            boardId,
            "In Progress",
            BoardBindingRules.EventEnter,
            ActionName: null,
            Filter: null,
            WorkflowSlug.From("bug-to-pr"),
            WorkflowRevision: 1,
            SpecHash: "sha256:" + new string('a', 64),
            Repo: "acme/app",
            InputMap: null,
            OutcomeDestination: "In Review",
            Revision: 1);
        var shown = Project(EventTypes.BoardBindingSaved, payload);

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(boardId.Value, shown.Payload.GetProperty("board").GetString());
        Assert.Equal(JsonValueKind.Null, shown.Payload.GetProperty("card").ValueKind);
    }

    [Fact]
    public void Board_pr_closed_deserializes_to_non_null_object_with_both_fields_null()
    {
        var payload = new BoardPrClosed("acme/app#42", Merged: true, BoardPrCloseReason.Binding, []);
        var shown = Project(EventTypes.BoardPrClosed, payload);

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(JsonValueKind.Null, shown.Payload.GetProperty("board").ValueKind);
        Assert.Equal(JsonValueKind.Null, shown.Payload.GetProperty("card").ValueKind);
    }

    [Fact]
    public void Home_brief_written_and_home_row_raised_deserialize_to_non_null_home_event_public()
    {
        var brief = new HomeBriefWritten(KnownInstants.Epoch, "facts", ["Private summary line"]);
        var shownBrief = Project(EventTypes.HomeBriefWritten, brief);

        Assert.Equal(JsonValueKind.Object, shownBrief.Payload.ValueKind);
        Assert.Equal(JsonValueKind.Null, shownBrief.Payload.GetProperty("id").ValueKind);
        Assert.False(shownBrief.Payload.TryGetProperty("lines", out _));

        var row = new HomeRow(
            HomeRowId.From("sindri:decision:1"),
            Version: 1,
            HomeKind.Decision,
            HomeGroup.NeedsYou,
            Title: "Private title",
            Facts: [],
            WaitsOn: "you",
            Since: KnownInstants.Epoch,
            Rank: new HomeRank(0, 1, 0, 0),
            BlocksList: [],
            Links: [],
            HomeState.Open,
            SnoozeUntil: null,
            DoneAt: null,
            Actions: [],
            Source: new HomeSource("sindri", KnownInstants.Epoch, Connection: null));
        var raised = new HomeRowRaised(row, []);
        var shownRaised = Project(EventTypes.HomeRowRaised, raised);

        Assert.Equal(JsonValueKind.Object, shownRaised.Payload.ValueKind);
        Assert.Equal(JsonValueKind.Null, shownRaised.Payload.GetProperty("id").ValueKind);
        Assert.False(shownRaised.Payload.TryGetProperty("row", out _));
    }

    [Fact]
    public void Home_act_sent_keeps_row_id_and_drops_action_details()
    {
        var rowId = HomeRowId.From("sindri:decision:99");
        var act = new HomeActSent(rowId, ActId.From("act-1"), "approve", "sha256:deadbeef");
        var shown = Project(EventTypes.HomeActSent, act);

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(rowId.Value, shown.Payload.GetProperty("id").GetString());
        Assert.False(shown.Payload.TryGetProperty("action", out _));
    }

    [Fact]
    public void Legacy_decision_recorded_without_repo_field_deserializes_to_public_payload()
    {
        var commandId = _h.Ids.New<CommandId>();
        var decisionId = DecisionId.From("DEC-00000000000000000000000000000001");
        var raw = $$"""{"commandId":"{{commandId.Value}}","decision":"{{decisionId.Value}}","choice":"approve","note":"private","by":"owner"}""";
        var entry = _h.Events.Entry(EventTypes.ProcessStopped, new ProcessStopped(1, 1, StopReason.Stop), "k");
        var row = new LedgerEvent(Sequence: 1, Epoch: 1, entry.Envelope with { Type = EventTypes.DecisionRecorded, Payload = raw }, "k", Item: null);

        var shown = PublicEvents.For(row, SliceHarness.Json, new PassThroughScrubber(), includeNonPublic: false).Value!;

        Assert.Equal(JsonValueKind.Object, shown.Payload.ValueKind);
        Assert.Equal(decisionId.Value, shown.Payload.GetProperty("decision").GetString());
        Assert.Equal(JsonValueKind.Null, shown.Payload.GetProperty("repo").ValueKind);
        Assert.False(shown.Payload.TryGetProperty("note", out _));
    }

    private PublicEvent Project<TPayload>(string eventType, TPayload payload)
    {
        var entry = _h.Events.Entry(eventType, payload, $"test:{eventType}");
        var row = new LedgerEvent(Sequence: 1, Epoch: 1, entry.Envelope, entry.IdempotencyKey, entry.Item);
        var result = PublicEvents.For(row, SliceHarness.Json, new PassThroughScrubber(), includeNonPublic: false);
        Assert.True(result.IsSuccess);
        Assert.NotNull(result.Value);
        return result.Value;
    }
}
