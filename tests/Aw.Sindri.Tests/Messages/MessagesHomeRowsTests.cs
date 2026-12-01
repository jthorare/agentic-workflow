using Aw.Kernel.Testing;
using Aw.Sindri.Core.Home;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.CollectMessagesHome;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Messages;

/// <summary>M1i's pure rules: which Needs reply rows raise a Home row and of which kind, the place words of a title, a ts as a time, and the tray count (Home spec §6.3).</summary>
[Lane(TestLane.Unit)]
public sealed class MessagesHomeRowsTests
{
    private static ThreadRow Row(ConversationKind kind, MessageClass cls) =>
        new("slack:dm:T0/D0", kind, "D0", new MessageTs("1767771000.000100")) { Class = cls };

    [Theory]
    [InlineData(ConversationKind.Dm, MessageClass.DirectQuestion, HomeKind.Dm)]
    [InlineData(ConversationKind.Mpim, MessageClass.ReviewAsk, HomeKind.Dm)]
    [InlineData(ConversationKind.Channel, MessageClass.DirectQuestion, HomeKind.Mention)]
    [InlineData(ConversationKind.Private, MessageClass.ReviewAsk, HomeKind.Mention)]
    public void Class_3_and_2_raise_a_dm_or_mention_row(ConversationKind conversation, MessageClass cls, HomeKind kind) =>
        Assert.Equal(kind, MessagesHomeRows.KindOf(Row(conversation, cls)));

    [Theory]
    [InlineData(MessageClass.Fyi)]
    [InlineData(MessageClass.None)]
    public void Class_1_and_none_raise_nothing(MessageClass cls) => Assert.Null(MessagesHomeRows.KindOf(Row(ConversationKind.Dm, cls)));

    [Theory]
    [InlineData(ConversationKind.Dm, "harbor", "DM")]
    [InlineData(ConversationKind.Mpim, "harbor", "group DM")]
    [InlineData(ConversationKind.Channel, "harbor", "#harbor")]
    [InlineData(ConversationKind.Private, "ops", "#ops")]
    public void A_place_is_dm_group_dm_or_the_channel_name(ConversationKind kind, string name, string place) => Assert.Equal(place, MessagesHomeRows.Place(kind, name));

    [Fact]
    public void A_ts_reads_as_its_whole_seconds() =>
        Assert.Equal(DateTimeOffset.FromUnixTimeSeconds(1767771000), MessagesHomeRows.Since(new MessageTs("1767771000.000100")));

    private static HomeRow Sample(HomeKind kind, HomeState state) => HomeRowSamples.Row() with
    {
        Kind = kind,
        State = state,
    };

    [Fact]
    public void The_tray_counts_open_rows_of_the_notifying_kinds_only()
    {
        HomeRow[] rows =
        [
            Sample(HomeKind.Dm, HomeState.Open),
            Sample(HomeKind.Mention, HomeState.Open),
            Sample(HomeKind.Mention, HomeState.Snoozed),
            Sample(HomeKind.ThreadReply, HomeState.Open),
            Sample(HomeKind.TodoDue, HomeState.Open),
        ];

        Assert.Equal(2, HomeTray.Count(rows));
    }
}
