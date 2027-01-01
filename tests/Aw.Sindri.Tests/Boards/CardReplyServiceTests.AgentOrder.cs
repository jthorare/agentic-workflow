using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which agent a card without one gets (issue 7145).</summary>
public sealed partial class CardReplyServiceTests
{
    [Fact]
    public async Task A_card_without_an_agent_gets_the_first_of_the_order()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Order.Unavailable.Clear();

        var told = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal("antigravity", Assert.Single(await Requests(w)).Target.Value);
        Assert.Null(told.Value.Note);
    }

    [Fact]
    public async Task The_card_says_why_an_earlier_agent_of_the_order_was_skipped()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var told = await (await Never.Start(w)).Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal("Antigravity is not installed, so Claude Code was taken.", told.Value.Note);
    }

    [Fact]
    public async Task A_card_with_an_agent_outside_the_key_starts_nothing_and_names_the_key()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var first = await Never.Start(w);
        first.Cards.Card = first.Cards.Card with { Agent = "codex" };
        w.Slice.Profiles.Live = UseKey.On((await w.Slice.Profiles.Latest(Token)).Value!.Profile, "claude-code");
        _ = await w.Slice.Profiles.Save(w.Slice.Profiles.Live.Value, Token);

        var refused = await first.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.Equal("SND-WAKE-009", refused.Error.Code);
        Assert.Contains("workflow.agent.use", refused.Error.Message, StringComparison.Ordinal);
        Assert.Empty(await Requests(w));
    }
}
