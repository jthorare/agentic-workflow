using System.Globalization;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Features.Boards.WipQueue;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column's skill on a card while as many agents run as 'boards.maxConcurrentAgents' allows.</summary>
public sealed partial class CardReplyServiceTests
{
    private static async Task<(World World, Never Card, IColumnSkills Columns, OtherAgents Others)> Full(string home)
    {
        var w = await World.Start(home);
        var card = await Never.Start(w, pr: "acme/app#42");
        Rule(card, "prChampion", ColumnSkillInput.Pull);
        var saved = w.Slice.Profiles.Live.Value;
        w.Slice.Profiles.Live = saved with { Profile = saved.Profile with { Boards = new BoardSettings { MaxConcurrentAgents = 1 } } };
        var others = new OtherAgents();
        card.Slots = new AgentWipLimiter(new AgentWipQueue(w.Slice.Clock), others, w.Slice.Profiles, card.Views, new FakeHostLoad());
        return (w, card, card.Columns(), others);
    }

    [Fact]
    public async Task A_skill_waits_without_an_agent_until_a_slot_is_free_and_then_starts_one()
    {
        var (w, card, columns, others) = await Full(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var sent = await columns.Send(Champion(Entry), Token);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("queued", sent.Value.Outcome);
        Assert.Empty(await Requests(w));
        Assert.Equal(Line42, Assert.Single((await w.Wakes.Open(_card, Token)).Value).Payload);

        others.Running = 0;
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(Line42, Assert.Single(await Requests(w)).Say);
    }

    [Fact]
    public async Task A_card_that_leaves_the_column_while_it_is_queued_starts_no_agent()
    {
        var (w, card, columns, others) = await Full(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await columns.Send(Champion(Entry), Token);

        card.Move("Doing");
        others.Running = 0;
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(await Requests(w));
        Assert.Empty((await w.Wakes.Open(_card, Token)).Value);
    }

    // why: a press of Start is the person's own choice, so the limit does not hold it
    [Fact]
    public async Task A_persons_start_on_a_queued_card_goes_past_the_limit()
    {
        var (w, card, columns, _) = await Full(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await columns.Send(Champion(Entry), Token);

        var pressed = await card.Waker().Handle(Wake(First, text: string.Empty), Token);

        Assert.True(pressed.IsSuccess, pressed.IsError ? pressed.Error.Message : null);
        _ = Assert.Single(await Requests(w));
    }

    /// <summary>Agents of other cards.</summary>
    private sealed class OtherAgents : IRunningCardAgents
    {
        public int Running { get; set; } = 1;

        public ValueTask<Result<IReadOnlyList<RunningCardAgent>>> Read(DateTimeOffset since, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Results.Success<IReadOnlyList<RunningCardAgent>>(
                [.. Enumerable.Range(0, Running).Select(static i => new RunningCardAgent(BoardCardId.From(string.Create(CultureInfo.InvariantCulture, $"crd-other-{i}")), BoardId.From("brd-1"), KnownInstants.Epoch, Works: true, Open: true))]));
    }
}
