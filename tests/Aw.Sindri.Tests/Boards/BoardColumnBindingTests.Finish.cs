using Aw.Kernel;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

public sealed partial class BoardColumnBindingTests
{
    private static readonly LaunchId _agent = LaunchId.From("LCH-00000000000000000000000000000001");

    private static readonly BoardColumnSkill[] _two = [new("rootCause"), new("review")];

    [Theory, Trait("Lane", "unit")]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public async Task The_line_asks_for_the_report_when_the_column_has_a_skill_after_it(int skills, bool asks)
    {
        var (rig, _) = await Sent([.. _two.Take(skills)]);

        Assert.Equal(asks, Assert.Single(rig.Columns.Sent).AsksReport);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_cards_agent_reports_once_and_the_card_says_so()
    {
        var (rig, card) = await Sent(_two);
        Assert.Equal("1 of 2: rootCause", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
        var agent = Finisher(rig, card, _agent);

        var done = await agent(new FinishColumnSkillRequest("/rootCause", ColumnReport.Done));
        await rig.CatchUp();
        var again = await agent(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked));

        Assert.Equal("1 of 2: rootCause - done", done.Value.Line);
        Assert.Equal("1 of 2: rootCause - done", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
        Assert.Contains("already", again.Error.Message, StringComparison.Ordinal);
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

    [Fact, Trait("Lane", "unit")]
    public async Task A_column_with_one_skill_waits_for_no_report()
    {
        var (rig, card) = await Sent(_two[0]);

        Assert.Null((await rig.Harness.Detail(card)).Card.AutoMove);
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

    private static Func<FinishColumnSkillRequest, ValueTask<Result<FinishColumnSkillResponse>>> Reports(Rig rig, NoWakes wakes, LaunchId? caller)
    {
        var session = A.Caller().Human().Build() with { Class = CallerClass.Session, Actor = "session:cli", Launch = caller };
        var service = new FinishColumnSkillService(rig.Bindings, rig.Cards, new CardHistoryEntries(), wakes, rig.Gate, new FixedCallerContextAccessor(session), new PassThroughScrubber());
        return asked => service.Handle(asked, Token);
    }
}
