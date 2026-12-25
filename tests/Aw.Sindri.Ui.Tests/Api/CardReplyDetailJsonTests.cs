using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;

namespace Aw.Sindri.Ui.Tests.Api;

[Lane(TestLane.Unit)]
public sealed class CardReplyDetailJsonTests
{
    [Fact]
    public void The_card_answer_reads_every_field_of_status_beside_card()
    {
        var read = Read("""{"card":{"version":4},"status":{"word":"Running","tone":"active","line":"Build","since":"2026-01-02T03:04:05+00:00","needsYou":true,"stage":"build","step":3,"steps":6}}""");

        Assert.Equal(new CardReplyVersionView(4), read.Card);
        Assert.Equal(new CardStatusView("Running", "active", "Build", new DateTimeOffset(2026, 1, 2, 3, 4, 5, TimeSpan.Zero), NeedsYou: true, "build", 3, 6), read.Status);
    }

    [Fact]
    public void A_status_that_began_at_no_time_is_read_without_one()
    {
        var read = Read("""{"card":{"version":4},"status":{"word":"Done","tone":"quiet","line":"Done","needsYou":false}}""");

        DateTimeOffset? since = read.Status!.Since;
        Assert.Null(since);
        Assert.Equal("Done", read.Status.Word);
    }

    [Fact]
    public void A_card_answer_without_status_reads_null()
    {
        var read = Read("""{"card":{"version":4}}""");

        Assert.Null(read.Status);
    }

    private static CardReplyDetailView Read(string json)
    {
        var read = AwJson.Deserialize<CardReplyDetailView>(System.Text.Encoding.UTF8.GetBytes(json), SindriApiClient.Json);
        Assert.True(read.IsSuccess);
        return read.Value;
    }
}
