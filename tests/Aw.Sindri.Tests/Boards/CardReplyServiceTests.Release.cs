using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Who releases an uncertain message of a card's queue (issue 6030): the owner or the paired phone.</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task The_paired_phone_releases_an_uncertain_message_and_it_is_never_sent_again()
    {
        var w = await World.Start(_home.Path);
        await LoseWake(w);
        using var caller = w.Slice.Callers.Enter(Caller("phone"));

        var released = await w.Release(First);
        var again = await w.Release(First);
        var repeated = await w.Reply(First);
        w.EndTurn();
        Assert.True((await w.Delivery.Pass(Token)).IsSuccess);

        Assert.True(released.IsSuccess, released.IsError ? released.Error.Message : null);
        Assert.Equal(("released", "released"), (released.Value.Outcome, again.Value.Outcome));
        Assert.Equal(CardWakeState.Released, (await w.Wakes.Find(First, Token)).Value!.State);
        Assert.Empty(w.Terminal.Sent);
        Assert.Equal(SindriErrors.ReplyNeedsNewId.Code, repeated.Error.Code);
        Assert.EndsWith("send it again with a new id.", repeated.Error.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("mate")]
    [InlineData("session")]
    [InlineData("workflow")]
    public async Task Only_a_person_releases_an_uncertain_message_and_others_are_told_who_does(string who)
    {
        var w = await World.Start(_home.Path);
        await LoseWake(w);
        using var caller = w.Slice.Callers.Enter(Caller(who));

        var refused = await w.Release(First);
        var unknown = await w.Release(Second);

        Assert.Equal("SND-WAKE-012", refused.Error.Code);
        Assert.Contains("look at the conversation first", refused.Error.Message, StringComparison.Ordinal);
        Assert.EndsWith("reply_not_active: no send with that id", unknown.Error.Message, StringComparison.Ordinal);
        Assert.Equal(CardWakeState.Uncertain, (await w.Wakes.Find(First, Token)).Value!.State);
    }

    private static async Task LoseWake(World w)
    {
        await w.Keep(First);
        _ = await w.Wakes.Take(_card, ownerOnly: false, Token);
        _ = await w.Wakes.Settle(First, proven: false, Token);
    }
}
