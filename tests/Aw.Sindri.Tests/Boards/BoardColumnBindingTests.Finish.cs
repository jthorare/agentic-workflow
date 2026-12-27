using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Text;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

public sealed partial class BoardColumnBindingTests
{
    private static readonly LaunchId _agent = LaunchId.From("LCH-00000000000000000000000000000001");

    private static readonly BoardColumnSkill[] _two = [new("rootCause"), new("review")];

    [Fact, Trait("Lane", "unit")]
    public async Task The_cards_agent_reports_once_and_the_card_says_so()
    {
        var (rig, card) = await Sent(_two);
        Assert.Equal("1 of 2: rootCause", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
        var agent = Finisher(rig, card, _agent);

        var done = await agent(new FinishColumnSkillRequest("/rootCause", ColumnReport.Done));
        await rig.CatchUp();
        var again = await agent(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked));
        var same = await agent(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));

        Assert.Equal("1 of 2: rootCause - done", done.Value.Line);
        Assert.Equal("1 of 2: rootCause - done", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
        Assert.Contains("already", again.Error.Message, StringComparison.Ordinal);
        Assert.Contains("already", same.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(ColumnReport.NeedsAnswer, ColumnReport.Done, "1 of 2: rootCause - done")]
    [InlineData(ColumnReport.Blocked, ColumnReport.Done, "1 of 2: rootCause - done")]
    [InlineData(ColumnReport.NeedsAnswer, ColumnReport.Blocked, "1 of 2: rootCause - blocked")]
    [InlineData(ColumnReport.Blocked, ColumnReport.NeedsAnswer, "1 of 2: rootCause - needs your answer")]
    public async Task A_later_report_replaces_one_that_is_not_done(ColumnReport first, ColumnReport later, string line)
    {
        var (rig, card) = await Sent(_two);
        var agent = Finisher(rig, card, _agent);

        _ = (await agent(new FinishColumnSkillRequest("rootCause", first))).Value;
        await rig.CatchUp();
        var replaced = await agent(new FinishColumnSkillRequest("rootCause", later));
        await rig.CatchUp();

        Assert.Equal(line, replaced.Value.Line);
        Assert.Equal(line, (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_resumed_agent_reports_and_the_launch_it_was_resumed_from_no_longer_does()
    {
        var (rig, card) = await Sent(_two);
        var resumed = LaunchId.From("LCH-00000000000000000000000000000002");
        var launches = new Conversation(Ran(_agent, sequence: 1), Ran(resumed, sequence: 2));
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, ColumnSkills.Request(card, Assert.Single(rig.Columns.Sent).EventKey), _agent));

        var old = await Reports(rig, wakes, _agent, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Blocked));
        var done = await Reports(rig, wakes, resumed, launches)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done));
        await rig.CatchUp();

        Assert.True(old.IsError);
        Assert.Equal("1 of 2: rootCause - done", done.Value.Line);
        Assert.Equal("1 of 2: rootCause - done", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_agents_note_is_cleaned_before_it_is_shortened()
    {
        var (rig, card) = await Sent(_two);
        var wakes = new NoWakes();
        wakes.Lines.Add(Delivered(card, ColumnSkills.Request(card, Assert.Single(rig.Columns.Sent).EventKey), _agent));
        var scrubber = new Recording();

        _ = (await Reports(rig, wakes, _agent, scrubber: scrubber)(new FinishColumnSkillRequest("rootCause", ColumnReport.Done, new string('a', 495) + "DUMMY-VALUE"))).Value;

        Assert.Equal(506, Assert.Single(scrubber.Seen).Length);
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

        Assert.Equal("1 of 1: rootCause - done", (await rig.Harness.Detail(card)).Card.AutoMove?.Text);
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
        var service = new FinishColumnSkillService(rig.Bindings, rig.Cards, new CardHistoryEntries(), wakes, rig.Gate, new FixedCallerContextAccessor(session), scrubber ?? new PassThroughScrubber(), launches ?? new Conversation());
        return asked => service.Handle(asked, Token);
    }

    private static LaunchRow Ran(LaunchId launch, long sequence) => new(
        launch, A.FirstItemId, Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "engine", LaunchState.Started,
        KnownInstants.Epoch, OutcomeAt: null, Code: null, Message: null, Stage: null, SessionId: SessionId.From("6f1d2c3b-4a5e-4f60-8a7b-9c0d1e2f3a4b"), ReportedSessionId: null,
        TabTitle: null, Viewer: null, Late: false, Attach: null, CatalogSource: null, ArgvHash: null, Ended: null,
        new LaunchStep(), sequence);

    private sealed class Recording : ITextScrubber
    {
        public List<string> Seen { get; } = [];

        public string Scrub(string text)
        {
            Seen.Add(text);
            return text;
        }
    }

    // the launch rows of one conversation
    private sealed class Conversation(params LaunchRow[] rows) : IViewReader
    {
        public ValueTask<Result<IReadOnlyList<TRow>>> List<TRow>(string view, CancellationToken cancellationToken)
            where TRow : class => ValueTask.FromResult(Results.Success<IReadOnlyList<TRow>>([.. rows.OfType<TRow>()]));

        public ValueTask<Result<TRow?>> Get<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<ViewRowSnapshot<TRow>>> GetSnapshot<TRow>(string view, string key, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Range<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> RangeDescending<TRow>(string view, string afterKey, string? beforeKey, int max, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<IReadOnlyList<TRow>>> Where<TRow>(string view, ViewColumn column, string value, CancellationToken cancellationToken)
            where TRow : class => throw new NotSupportedException();

        public ValueTask<Result<string>> Mark(string view, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<ProjectorState?>> State(CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
