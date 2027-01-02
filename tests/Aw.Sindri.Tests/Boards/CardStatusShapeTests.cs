using System.Text.Json;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Ids;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Seam A of the work team: the words and tones of a card's status, and no status at all until W6 fills it.</summary>
public sealed class CardStatusShapeTests
{
    [Fact, Trait("Lane", "unit")]
    public void The_words_and_tones_are_the_ones_of_the_seam()
    {
        Assert.Equal(
            ["Hands-off", "Needs you", "Running", "Mate", "Waiting", "Shipped", "Merged", "Done", "Stopped", "Idle"],
            Enum.GetValues<CardStatusWord>().Select(word => Text(word)),
            StringComparer.Ordinal);
        Assert.Equal(["quiet", "active", "waiting", "failed", "ok"], Enum.GetValues<CardStatusTone>().Select(tone => Text(tone)), StringComparer.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_card_without_a_status_has_no_status_field()
    {
        var view = new BoardCardView(new BoardCardRow(BoardCardId.From("crd-1"), BoardId.From("brd-1"), "Todo", "Fix the login", IssueKey: null, PrimaryPr: null, HandsOff: false, Version: 1, DateTimeOffset.UnixEpoch), Pr: null, [], []);

        Assert.False(JsonDocument.Parse(JsonSerializer.Serialize(view, SliceHarness.Json)).RootElement.TryGetProperty("status", out _));
    }

    private static string Text<T>(T value) => JsonSerializer.Deserialize<string>(JsonSerializer.Serialize(value, SliceHarness.Json), SliceHarness.Json)!;
}
