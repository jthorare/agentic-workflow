using Aw.Kernel;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

public sealed partial class BoardColumnBindingTests
{
    private static readonly LaunchId _agent = LaunchId.From("LCH-00000000000000000000000000000001");

    private static readonly BoardColumnSkill[] _two = [new("rootCause"), new("review")];

    [Theory, Trait("Lane", "unit")]
    [InlineData("/rootCause")]
    [InlineData("$rootCause")]
    public async Task The_cards_agent_reports_once_and_the_card_says_so(string typed)
    {
        var (rig, card) = await Sent(_two[0]);
        Assert.Equal("1 of 1: rootCause", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
        var agent = Finisher(rig, card, _agent);

        var done = await agent(new FinishColumnSkillRequest(typed, ColumnReport.Done));
        await rig.CatchUp();
        var again = await agent(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked));
        var same = await agent(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));

        Assert.Equal("1 of 1: rootCause - done", done.Value.Line);
        Assert.Equal("rootCause ended with done. This column names no next column for that. Move the card by hand.", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
        Assert.Contains("already", again.Error.Message, StringComparison.Ordinal);
        Assert.Contains("already", same.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(ColumnReport.NeedsAnswer, ColumnReport.Done, "1 of 2: rootCause - done", "2 of 2: review")]
    [InlineData(ColumnReport.Blocked, ColumnReport.Done, "1 of 2: rootCause - done", "2 of 2: review")]
    [InlineData(ColumnReport.NeedsAnswer, ColumnReport.Blocked, "1 of 2: rootCause - blocked", "rootCause ended with blocked. The agent can't go on.")]
    [InlineData(ColumnReport.Blocked, ColumnReport.NeedsAnswer, "1 of 2: rootCause - needs your answer", "rootCause ended with needs-answer. The agent waits for your answer.")]
    public async Task A_later_report_replaces_one_that_is_not_done(ColumnReport first, ColumnReport later, string line, string shown)
    {
        var (rig, card) = await Sent(_two);
        var agent = Finisher(rig, card, _agent);

        _ = (await agent(new FinishColumnSkillRequest("rootCause", first))).Value;
        await rig.CatchUp();
        var replaced = await agent(new FinishColumnSkillRequest("rootCause", later));
        await rig.CatchUp();

        Assert.Equal(line, replaced.Value.Line);
        Assert.Equal(shown, (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resumed_agent_reports_and_the_launch_it_was_resumed_from_no_longer_does()
    {
        var (rig, card) = await Sent(_two);
        var resumed = LaunchId.From("LCH-00000000000000000000000000000002");
        var launches = new ConversationViews(ConversationViews.Ran(_agent, sequence: 1), ConversationViews.Ran(resumed, sequence: 2));
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, ColumnSkills.Request(card, Assert.Single(rig.Columns.Sent).EventKey), _agent));

        var old = await Reports(rig, wakes, _agent, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked));
        var done = await Reports(rig, wakes, resumed, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));
        await rig.CatchUp();

        Assert.True(old.IsError);
        Assert.Equal("1 of 2: rootCause - done", done.Value.Line);
        Assert.Equal("2 of 2: review", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_agents_note_is_cleaned_before_it_is_shortened_and_control_characters_are_escaped()
    {
        var (rig, card) = await Sent(_two[0]);
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, ColumnSkills.Request(card, Assert.Single(rig.Columns.Sent).EventKey), _agent));
        var scrubber = new Recording();

        _ = (await Reports(rig, wakes, _agent, scrubber: scrubber)(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked, "\x1b[31m" + new string('a', 495) + "DUMMY-VALUE"))).Value;
        await rig.CatchUp();

        Assert.Equal(511, Assert.Single(scrubber.Seen).Length);
        var shown = (await rig.Harness.Detail(card)).Card.AutoMove?.Text;
        Assert.Contains("\\x1B[31m", shown, StringComparison.Ordinal);
        Assert.DoesNotContain("\x1b", shown, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("review", "LCH-00000000000000000000000000000001")]
    [InlineData("rootCause", "LCH-00000000000000000000000000000002")]
    public async Task Another_skill_or_another_agent_changes_nothing(string skill, string launch)
    {
        var (rig, card) = await Sent(_two);

        var refused = await Finisher(rig, card, LaunchId.From(launch))(new FinishColumnSkillRequest(skill, ColumnReport.Done));
        await rig.CatchUp();

        Assert.True(refused.IsError);
        Assert.Equal("1 of 2: rootCause", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_agent_reports_for_its_own_card_and_another_cards_agent_never_does()
    {
        var (rig, first) = await Sent(_two);
        var second = (await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Other bug", "ENG-13")).Id;
        await HumanMove(rig, second, Doing);
        await rig.CatchUp();
        var other = LaunchId.From("LCH-00000000000000000000000000000002");
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(first, ColumnSkills.Request(first, rig.Columns.Sent[0].EventKey), _agent));
        wakes.Lines.Add(Delivered(second, ColumnSkills.Request(second, rig.Columns.Sent[1].EventKey), other));

        var done = await Reports(rig, wakes, other)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));
        await rig.CatchUp();

        Assert.Equal(second.Value, done.Value.Card);
        Assert.Equal("1 of 2: rootCause", (await rig.Harness.Detail(first)).Card.AutoMove?.Text);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("LCH-00000000000000000000000000000003")]   // an agent that no card's column sent a line to
    [InlineData(null)]                                     // a session Sindri did not launch
    public async Task A_caller_with_no_card_reports_nothing(string? launch)
    {
        var (rig, card) = await Sent(_two);
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, ColumnSkills.Request(card, Assert.Single(rig.Columns.Sent).EventKey), _agent));

        var refused = await Reports(rig, wakes, launch is null ? null : LaunchId.From(launch))(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));
        await rig.CatchUp();

        Assert.True(refused.IsError);
        Assert.Equal("1 of 2: rootCause", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    // why: most columns have one skill, and its end is what a person waits to see
    [Fact, Trait("Lane", "unit")]
    public async Task A_columns_one_skill_shows_its_line_and_the_report_ends_it()
    {
        var (rig, card) = await Sent(_two[0]);
        Assert.Equal("1 of 1: rootCause", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);

        _ = (await Finisher(rig, card, _agent)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done))).Value;
        await rig.CatchUp();

        Assert.StartsWith("rootCause ended with done.", (await rig.Harness.Detail(card)).Card.AutoMove?.Text, StringComparison.Ordinal);
    }

    // why: a line sent by a build before this one has nothing to report about, and the card says nothing wrong
    [Fact, Trait("Lane", "unit")]
    public async Task A_card_with_no_column_state_shows_no_line_and_takes_no_report()
    {
        var rig = await Rig.Start();
        var card = (await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12")).Id;
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, "3f2b8a10-5c1e-4d7a-9b61-0a4c2e8f9d11", _agent));

        var refused = await Reports(rig, wakes, _agent)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));

        Assert.True(refused.IsError);
        Assert.Null((await rig.Harness.Detail(card)).Card.AutoMove);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_stale_report_from_an_earlier_skill_never_overwrites_the_running_next_skill()
    {
        var (rig, card) = await Sent(_two);
        var first = (await rig.Harness.Detail(card)).Card.ColumnRun!;
        await Says(rig, card, ColumnReport.Done);
        Assert.Equal((2, "2 of 2: review"), ((await rig.Harness.Detail(card)).Card.ColumnRun?.Position, (await rig.Harness.Detail(card)).Card.AutoMove?.Text));

        await rig.Harness.Record(EventTypes.BoardColumnReported, new BoardColumnReported(card, first.Entry, Position: 1, ColumnReport.Blocked, "old"), "stale-pos-1");
        await rig.CatchUp();
        var router = new ColumnOutcomeRouter(rig.Bindings, rig.Cards, rig.Gate, new CardHistoryEntries(), rig.Dispatcher, rig.Harness.Boards.Slice.Callers, new PassThroughScrubber());
        Assert.True((await router.Route(new ColumnOutcome(card, first with { Reported = ColumnReport.Blocked }, ColumnReport.Blocked, "old", Sequence: 999), Token)).IsSuccess);
        await rig.CatchUp();

        var shown = (await rig.Harness.Detail(card)).Card;
        Assert.Equal((2, null, "2 of 2: review"), (shown.ColumnRun?.Position, shown.ColumnRun?.Reported, shown.AutoMove?.Text));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_removed_card_refuses_finish_and_a_moved_hands_off_card_is_not_overwritten()
    {
        var (rig, card) = await Routed(done: null, ("clean", Review));
        var before = (await rig.Harness.Detail(card)).Card;
        _ = (await rig.Cards.SetRemoved(new BoardCardArchiving(card, Archived: true, before.Version), Token)).Value;
        await rig.CatchUp();
        var line = Assert.Single(rig.Columns.Sent);
        var router1 = new ColumnOutcomeRouter(rig.Bindings, rig.Cards, rig.Gate, new CardHistoryEntries(), rig.Dispatcher, rig.Harness.Boards.Slice.Callers, new PassThroughScrubber());

        var refused = await router1.Record(card, _agent.Value, new FinishColumnSkillRequest(line.Skill, ColumnReport.Clean), Token);

        Assert.Equal(SindriErrors.CardHandsOff.Code, refused.Error.Code);

        var (rig2, card2) = await Routed(done: null, ("clean", Review));
        var run2 = (await rig2.Harness.Detail(card2)).Card.ColumnRun!;
        _ = (await rig2.Cards.SetHandsOff(new BoardCardFlagging(card2, HandsOff: true), Token)).Value;
        await rig2.CatchUp();
        await HumanMove(rig2, card2, "Drafts");
        await rig2.CatchUp();
        var router = new ColumnOutcomeRouter(rig2.Bindings, rig2.Cards, rig2.Gate, new CardHistoryEntries(), rig2.Dispatcher, rig2.Harness.Boards.Slice.Callers, new PassThroughScrubber());
        Assert.True((await router.Route(new ColumnOutcome(card2, run2 with { Reported = ColumnReport.Clean }, ColumnReport.Clean, Note: null, Sequence: 999), Token)).IsSuccess);
        await rig2.CatchUp();

        var after = (await rig2.Harness.Detail(card2)).Card;
        Assert.Equal(("Drafts", null), (after.Column, after.AutoMove));
    }

    private static async Task<(Rig Rig, BoardCardId Card)> Sent(params BoardColumnSkill[] skills)
    {
        var rig = await Rig.Start();
        await rig.SaveSkills(skills);
        var card = await rig.AddCard(BoardCardsHarness.Bugs, "To Do", "Fix crash", "ENG-12");
        await HumanMove(rig, card.Id, Doing);
        await rig.CatchUp();
        return (rig, card.Id);
    }

    // the column's line, delivered to _agent, reported on by the launch given
    private static Func<FinishColumnSkillRequest, ValueTask<Result<FinishColumnSkillResponse>>> Finisher(Rig rig, BoardCardId card, LaunchId caller)
    {
        var request = ColumnSkills.Request(card, Assert.Single(rig.Columns.Sent).EventKey);
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, request, _agent));
        return Reports(rig, wakes, caller);
    }

    private static CardWake Delivered(BoardCardId card, string request, LaunchId to) =>
        new(card, request, "hash", "/rootCause", CardWakeState.Delivered) { Launch = to.Value };

    private static Func<FinishColumnSkillRequest, ValueTask<Result<FinishColumnSkillResponse>>> Reports(Rig rig, NoWakes wakes, LaunchId? caller, IViewReader? launches = null, ITextScrubber? scrubber = null)
    {
        var session = A.Caller().Human().Build() with { Class = CallerClass.Session, Actor = "session:cli", Launch = caller };
        var service = new FinishColumnSkillService(
            rig.Bindings,
            wakes,
            new CardCallerAgent(new FixedCallerContextAccessor(session), launches ?? new ConversationViews()),
            new ColumnOutcomeRouter(rig.Bindings, rig.Cards, rig.Gate, new CardHistoryEntries(), rig.Dispatcher, rig.Harness.Boards.Slice.Callers, scrubber ?? new PassThroughScrubber()),
            new OpenCommandGate());
        return asked => service.Handle(asked, Token);
    }

    private sealed class OpenCommandGate : ICommandGate
    {
        public ValueTask<IDisposable?> Enter(CancellationToken cancellationToken) => ValueTask.FromResult<IDisposable?>(null);
    }

    private sealed class Recording : ITextScrubber
    {
        public List<string> Seen { get; } = [];

        public string Scrub(string text)
        {
            Seen.Add(text);
            return text;
        }
    }
}
