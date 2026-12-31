using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which text brings the brief of a card's column to its agent (issue 6858).</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Guidance = "Keep it small.";

    private static CardColumnBrief BriefOf(BoardCardDetail card, bool skill, long shift = 0)
    {
        var entry = new CardHistoryEntries().Current(card, Token).AsTask().Result.Value;
        return new CardColumnBrief(entry.Column, entry.Entry + shift, skill, Guidance, []);
    }

    [Fact]
    public async Task ColumnBrief_goes_with_a_new_agents_line()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Briefs.Answer = static c => BriefOf(c, skill: true);

        _ = await columns.Send(Champion(Entry), Token);

        Assert.Contains(Guidance, Assert.Single(await Requests(w)).ColumnBrief, StringComparison.Ordinal);
        Assert.Empty(await Recorded(w));   // a skill's line brings it each time
    }

    [Fact]
    public async Task ColumnBrief_is_written_before_each_line_is_typed()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: true);
        var typed = -1;
        w.Files.OnBrief = () => typed = w.Terminal.Sent.Count;

        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        var (to, prompt, context) = Assert.Single(w.Files.Briefs);
        Assert.Equal((launch, Line42), (to, prompt));
        Assert.Contains(Guidance, context, StringComparison.Ordinal);
        Assert.Equal((0, 1), (typed, w.Terminal.Sent.Count));
    }

    [Fact]
    public async Task ColumnBrief_of_another_entry_is_left_out_and_the_line_goes_in()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: true, shift: 1);

        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal([Line42], w.Terminal.Sent);
        Assert.Null(Assert.Single(w.Files.Briefs).Context);
    }

    [Fact]
    public async Task ColumnBrief_that_fails_to_read_or_write_leaves_the_line_going_in()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Fails = true;

        var sent = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal("delivered", sent.Value.Outcome);
        Assert.Equal([Line42], w.Terminal.Sent);
    }

    [Fact]
    public async Task ColumnBrief_of_a_dropped_line_is_never_written()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        card.Briefs.Answer = static c => BriefOf(c, skill: true);
        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        card.Move("Done");
        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Terminal.Sent);
        Assert.Empty(w.Files.Briefs);
    }

    [Fact]
    public async Task ColumnBrief_goes_with_no_owners_message_in_a_column_with_a_skill()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: true);

        _ = await card.Waker().Handle(Wake(Second, text: Typed), Token);

        _ = Assert.Single(w.Terminal.Sent);
        Assert.All(w.Files.Briefs, static b => Assert.Null(b.Context));
    }

    [Fact]
    public async Task ColumnBrief_of_a_column_without_a_skill_goes_with_the_next_text_once_also_after_a_restart()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: false);

        _ = await card.Waker().Handle(Wake(Second, text: Typed), Token);
        w.Slice.Clock.Advance(TimeSpan.FromMinutes(5));
        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        card.Turns = null;   // a restart forgets what this process remembered
        _ = await card.Waker().Handle(Wake(Third, text: "more"), Token);

        Assert.Equal(2, w.Terminal.Sent.Count);
        Assert.Equal([true, false], w.Files.Briefs.Select(static b => b.Context is not null));
        Assert.Equal(launch, Assert.Single(await Recorded(w)).Launch);
    }

    [Fact]
    public async Task ColumnBrief_of_a_refused_text_is_not_recorded_and_its_file_stays_as_the_sign()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: false);
        w.Terminal.Next = CardReplySend.Refused;

        _ = await card.Waker().Handle(Wake(Second, text: Typed), Token);

        Assert.NotNull(Assert.Single(w.Files.Briefs).Context);
        Assert.Empty(await Recorded(w));
    }

    [Fact]
    public async Task ColumnBrief_of_a_column_without_a_skill_goes_with_a_new_agents_first_message()
    {
        var (w, card, _) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Briefs.Answer = static c => BriefOf(c, skill: false);

        _ = await card.Waker().Handle(Wake(Second, text: Typed), Token);

        var asked = Assert.Single(await Requests(w));
        Assert.Contains(Guidance, asked.ColumnBrief, StringComparison.Ordinal);
        Assert.Equal(asked.Launch, Assert.Single(await Recorded(w)).Launch);
    }

    [Fact]
    public async Task ColumnBrief_that_the_hook_never_took_comes_again_with_the_next_text()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: false);
        await card.Briefing.Went(_card, launch, await card.Briefing.ForText(_card, launch, Token));
        Assert.Null(await card.Briefing.ForText(_card, launch, Token));

        _ = w.Files.BriefsWaiting.Add(launch);

        Assert.NotNull(await card.Briefing.ForText(_card, launch, Token));
    }

    [Fact]
    public async Task ColumnBrief_of_a_refused_skill_line_is_taken_away()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: true);
        w.Terminal.Next = CardReplySend.Refused;

        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal([true, false], w.Files.Briefs.Select(static b => b.Context is not null));
    }

    [Fact]
    public async Task ColumnBrief_that_cannot_be_written_is_not_recorded_as_sent()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: false);
        w.Files.BriefFails = true;

        _ = await card.Waker().Handle(Wake(Second, text: Typed), Token);

        _ = Assert.Single(w.Terminal.Sent);
        Assert.Empty(await Recorded(w));
    }

    [Fact]
    public async Task ColumnBrief_follows_the_card_as_it_is_now_and_stays_away_from_a_hands_off_card_and_a_steps_agent()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: true);
        card.Briefs.Answer = static c => BriefOf(c, skill: false);
        var before = await card.Briefing.ForText(_card, launch, Token);

        card.Move("Done");
        var moved = await card.Briefing.ForText(_card, launch, Token);
        card.Views.Launches[^1] = card.Views.Launches[^1] with { Step = card.Views.Launches[^1].Step with { Run = "WFR-1" } };
        var step = await card.Briefing.ForText(_card, launch, Token);
        card.Views.Launches[^1] = card.Views.Launches[^1] with { Step = card.Views.Launches[^1].Step with { Run = null } };
        card.HandOff();
        var handsOff = await card.Briefing.ForText(_card, launch, Token);

        Assert.NotEqual(before!.Entry, moved!.Entry);
        Assert.Null(step);
        Assert.Null(handsOff);
    }

    [Fact]
    public async Task ColumnBrief_goes_with_the_owners_reply_once_and_without_its_outer_spaces()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = w.Files.Reporting.Add(_launch);
        _ = w.Views.Unborn.Add(_runLaunch);   // the card's own agent alone
        w.Briefs.Answer = static c => BriefOf(c, skill: false);

        _ = await w.Reply(First, " do it ");
        _ = await w.Reply(Second, "and more");

        Assert.Equal([" do it ", "and more"], w.Terminal.Sent);
        Assert.Equal([("do it", true), ("and more", false)], w.Files.Briefs.Select(static b => (b.Prompt, b.Context is not null)));
        Assert.Equal(_launch, Assert.Single(await Recorded(w)).Launch);
    }

    [Fact]
    public async Task ColumnBrief_is_not_asked_for_with_another_agent_than_Claude_Code()
    {
        var (w, card, _) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Briefs.Answer = static c => BriefOf(c, skill: false);

        _ = await card.Waker().Handle(Choose(First, "codex"), Token);

        Assert.Null(Assert.Single(await Requests(w)).ColumnBrief);
        Assert.Empty(await Recorded(w));
    }

    // issue 7124: the text that never got there goes out once more, and so does its brief
    [Fact]
    public async Task ColumnBrief_goes_out_again_with_a_message_that_never_got_there()
    {
        var (w, _) = await Talking();
        _ = w.Views.Unborn.Add(_runLaunch);
        w.Briefs.Answer = static c => BriefOf(c, skill: false);
        await Lose(w);
        _ = w.Files.BriefsWaiting.Add(_launch);

        w.Terminal.Next = CardReplySend.Sent;
        await Pass(w, seconds: 60);

        Assert.Equal([Line, Line], w.Terminal.Sent);
        Assert.Equal([true, true], w.Files.Briefs.Select(static b => b.Context is not null));
    }

    [Fact]
    public async Task ColumnBrief_of_a_refused_reply_is_not_recorded_and_its_file_stays_as_the_sign()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = w.Files.Reporting.Add(_launch);
        _ = w.Views.Unborn.Add(_runLaunch);   // the card's own agent alone
        w.Briefs.Answer = static c => BriefOf(c, skill: false);
        w.Terminal.Next = CardReplySend.Refused;

        _ = await w.Reply(First);

        Assert.NotNull(Assert.Single(w.Files.Briefs).Context);
        Assert.Empty(await Recorded(w));
    }

    private static async Task<IReadOnlyList<BoardColumnBriefSent>> Recorded(World w) =>
        [.. (await w.Ledger.ReadAfter(0, 1000, Token)).Value.Where(static e => e.Envelope.Type == EventTypes.BoardColumnBriefSent).Select(e => w.Slice.Events.Payload<BoardColumnBriefSent>(e).Value)];

    /// <summary>What the card's column says.</summary>
    internal sealed class SaidBrief : ICardColumnBrief
    {
        public Func<BoardCardDetail, CardColumnBrief?> Answer { get; set; } = static _ => null;

        public bool Fails { get; set; }

        public ValueTask<Result<CardColumnBrief?>> Current(BoardCardDetail card, CancellationToken cancellationToken) =>
            ValueTask.FromResult(Fails ? SindriErrors.NotRunning.With("no views") : Results.Success(Answer(card)));
    }
}
