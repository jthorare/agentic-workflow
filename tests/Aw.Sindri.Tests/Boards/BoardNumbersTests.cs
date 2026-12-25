using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A board's numbers over made-up events (team card W15): what counts as finished, rescued, waiting and repeated.</summary>
[Trait("Lane", "unit")]
public sealed class BoardNumbersTests
{
    private const string Done = "Done";

    [Fact]
    public async Task A_made_up_week_has_its_numbers()
    {
        var w = await MadeUpWeek();

        var numbers = (await w.Read()).Numbers;

        Assert.Equal(12, numbers.Cards);
        Assert.Equal(4, numbers.Finished);
        Assert.Equal((3, 1, 0, 1, 1, 0), (numbers.Rescues.Cards, numbers.Rescues.StartedAgain, numbers.Rescues.Cancelled, numbers.Rescues.MovedBack, numbers.Rescues.HandsOff, numbers.Rescues.TakenOver));
        Assert.Equal(new BoardWait(2, 1200, 1800), numbers.WaitForPerson);
        Assert.Equal(new BoardWait(1, 120, 120), numbers.WaitForMachine);
        Assert.Equal((1, 0), (numbers.Repeats.Runs, numbers.Repeats.AfterRestart));
        Assert.Equal(new BoardRepeatedStep("build", "plan", 1), Assert.Single(numbers.Repeats.Named));
        Assert.Null(numbers.ContinuedBySindri);
    }

    // twelve cards: 1 to 4 finish with a merged PR, 5 reaches Done with nothing merged, 6 to 8 are rescued, 9 waits
    private static async Task<Week> MadeUpWeek()
    {
        var w = await Week.Start();
        for (var n = 1; n <= 12; n++)
        {
            await w.Add(n);
        }

        for (var n = 1; n <= 4; n++)
        {
            await w.Move(n, Done);
            await w.Merged(n);
        }

        await w.Move(5, Done);
        await w.Move(8, "In Review");
        await w.Run(6, "build", occurrence: "1");
        await w.Node(6, "build", "1", "plan");
        using (w.Human())
        {
            await w.HandsOff(7);
            await w.Move(8, "To Do");
            await w.Run(6, "build", occurrence: "3", kind: "rerun");
        }

        await w.Node(6, "build", "3", "plan");
        await w.Run(9, "build", occurrence: "2");
        await w.Question(9, "2", "ask");
        w.Wait(TimeSpan.FromMinutes(10));
        await w.Answer(9, "2", "ask");
        await w.Slot(9, "2", "work", "launch slot (waiting)");
        w.Wait(TimeSpan.FromMinutes(2));
        await w.Slot(9, "2", "work", waitingOn: null);
        await w.Question(9, "2", "again");
        w.Wait(TimeSpan.FromMinutes(30));
        return w;
    }

    [Fact]
    public async Task A_card_rescued_twice_counts_once()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Move(1, "In Review");
        using (w.Human())
        {
            await w.HandsOff(1);
            await w.Move(1, "To Do");
        }

        var rescues = (await w.Read()).Numbers.Rescues;

        Assert.Equal((1, 1, 1), (rescues.Cards, rescues.MovedBack, rescues.HandsOff));
        Assert.Equal(["moved back", "hands-off"], Assert.Single(rescues.Named).Reasons);
    }

    [Fact]
    public async Task A_renamed_column_keeps_its_finished_and_moved_back_cards_counted()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Move(1, Done);
        await w.Merged(1);
        await w.Add(2);
        await w.Move(2, "In Review");
        using (w.Human())
        {
            await w.Move(2, "To Do");
        }

        await w.Rename((Done, "Shipped"), ("In Review", "QA"));

        var numbers = (await w.Read()).Numbers;

        Assert.Equal((1, 1), (numbers.Finished, numbers.Rescues.MovedBack));
    }

    [Fact]
    public async Task What_the_control_plane_does_itself_is_no_rescue()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.HandsOff(1);
        await w.Move(1, "In Review");
        await w.Move(1, "To Do");
        await w.Run(1, "build", occurrence: "3", kind: "rerun", by: "service:workflow");

        Assert.Equal(0, (await w.Read()).Numbers.Rescues.Cards);
    }

    [Fact]
    public async Task A_slot_wait_that_turns_into_a_memory_wait_is_one_wait_for_the_machine()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Run(1, "build", occurrence: "1");
        await w.Slot(1, "1", "work", NodeAgentStates.SlotWait);
        w.Wait(TimeSpan.FromMinutes(2));
        await w.Slot(1, "1", "work", MemoryWaits.Sentence + "1 GB free");
        w.Wait(TimeSpan.FromMinutes(3));
        await w.Slot(1, "1", "work", waitingOn: null);

        Assert.Equal(new BoardWait(1, 300, 300), (await w.Read()).Numbers.WaitForMachine);
    }

    [Theory]
    [InlineData("sindri", 0, 1)]
    [InlineData("person", 1, 0)]
    public async Task A_continued_run_is_a_rescue_only_when_a_person_continued_it(string by, int rescued, int itself)
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Run(1, "build", occurrence: "1");
        await w.Node(1, "build", "1", "plan");
        await w.Run(1, "build", occurrence: "2");
        await w.Continued("2", by);
        await w.Node(1, "build", "2", "plan");

        var numbers = (await w.Read()).Numbers;

        Assert.Equal(rescued, numbers.Rescues.Cards);
        Assert.Equal(itself, numbers.ContinuedBySindri);
        Assert.Equal((0, 1), (numbers.Repeats.Runs, numbers.Repeats.AfterRestart));
    }

    [Fact]
    public async Task A_persons_cancel_of_a_running_run_is_a_rescue_and_the_control_planes_is_not()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Add(2);
        await w.Run(1, "build", occurrence: "1");
        await w.Run(2, "build", occurrence: "2");
        await w.CancelCommand("human:cli");
        await w.Cancelled("1");
        w.Wait(TimeSpan.FromHours(1));
        await w.Cancelled("2");

        var rescues = (await w.Read()).Numbers.Rescues;

        Assert.Equal((1, 1), (rescues.Cards, rescues.Cancelled));
        Assert.Equal("Card 1", Assert.Single(rescues.Named).Title);
    }

    [Fact]
    public async Task A_done_card_that_was_archived_with_nothing_merged_is_not_finished()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Move(1, Done);
        await w.Archive(1, Done);

        Assert.Equal(0, (await w.Read()).Numbers.Finished);
    }

    [Theory]
    [InlineData("github.pr.merged", 1, 1)]
    [InlineData("github.pr.closed", 1, 0)]
    [InlineData("github.pr.merged", 99, 0)]
    public async Task A_run_started_by_the_cards_own_merge_event_is_a_merge_record(string kind, int number, int finished)
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Move(1, Done);
        await w.PrEvent(kind, number);

        Assert.Equal(finished, (await w.Read()).Numbers.Finished);
    }

    [Theory]
    [InlineData("remote:dev_01", 1)]
    [InlineData("human:mate", 0)]
    [InlineData("session:mcp", 0)]
    public async Task A_person_is_one_at_the_computer_or_on_a_paired_device_and_never_the_mate(string by, int rescued)
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Run(1, "build", occurrence: "1");
        await w.Run(1, "build", occurrence: "2", kind: "rerun", by: by);

        Assert.Equal(rescued, (await w.Read()).Numbers.Rescues.StartedAgain);
    }

    [Fact]
    public async Task A_queued_cancel_uses_up_its_own_command()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Add(2);
        await w.Run(1, "build", occurrence: "1");
        await w.Run(2, "build", occurrence: "2");
        await w.Cancelled("1", by: "human:cli");
        await w.CancelCommand("human:cli");
        w.Wait(TimeSpan.FromSeconds(30));
        await w.Cancelled("2");

        var rescues = (await w.Read()).Numbers.Rescues;

        Assert.Equal("Card 1", Assert.Single(rescues.Named).Title);
    }

    [Fact]
    public async Task A_repeated_cancel_command_takes_no_second_run()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Add(2);
        await w.Run(1, "build", occurrence: "1");
        await w.Run(2, "build", occurrence: "2");
        await w.CancelCommand("human:cli");
        w.Wait(TimeSpan.FromSeconds(5));
        await w.CancelCommand("human:cli");
        w.Wait(TimeSpan.FromSeconds(5));
        await w.Cancelled("1");
        w.Wait(TimeSpan.FromSeconds(30));
        await w.Cancelled("2");

        var rescues = (await w.Read()).Numbers.Rescues;

        Assert.Equal("Card 1", Assert.Single(rescues.Named).Title);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_wait_that_reaches_into_the_period_counts_its_card(bool answered)
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Run(1, "build", occurrence: "1");
        await w.Question(1, "1", "ask");
        w.Wait(TimeSpan.FromDays(8));
        if (answered)
        {
            await w.Answer(1, "1", "ask");
        }

        var read = await w.Read();

        Assert.Equal((1, 1), (read.Numbers.Cards, read.Numbers.WaitForPerson.Count));
    }

    [Fact]
    public async Task A_step_a_person_took_over_is_a_rescue()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Run(1, "build", occurrence: "1");
        await w.TakenOver("1", "plan", "human:ui");

        Assert.Equal(1, (await w.Read()).Numbers.Rescues.TakenOver);
    }

    [Fact]
    public async Task A_week_with_nothing_says_no_cards()
    {
        var w = await Week.Start();
        await w.Add(1);
        w.Wait(TimeSpan.FromDays(30));

        var read = await w.Read();

        Assert.Equal(0, read.Numbers.Cards);
        var text = BoardNumbersVerb.Text(read);
        Assert.EndsWith("\nno cards", text, StringComparison.Ordinal);
        Assert.DoesNotContain("%", text, StringComparison.Ordinal);
    }

    [Fact]
    public async Task The_public_form_names_no_board_card_or_workflow()
    {
        var w = await Week.Start();
        await w.Add(1);
        await w.Run(1, "secretflow", occurrence: "1");
        await w.Node(1, "secretflow", "1", "secretstep");
        await w.Run(1, "secretflow", occurrence: "2");
        await w.Node(1, "secretflow", "2", "secretstep");
        using (w.Human())
        {
            await w.HandsOff(1);
        }

        var read = await w.Read(numbersOnly: true);
        var sent = System.Text.Encoding.UTF8.GetString(AwJson.Serialize(read, SliceHarness.Json)) + BoardNumbersVerb.Text(read);

        Assert.Equal((1, 1), (read.Numbers.Rescues.Cards, read.Numbers.Repeats.Runs));
        foreach (var name in (string[])["Work", "Card 1", "secretflow", "secretstep"])
        {
            Assert.DoesNotContain(name, sent, StringComparison.Ordinal);
        }
    }

    [Fact]
    public async Task An_unknown_board_is_refused()
    {
        var w = await Week.Start();

        var read = await w.Service().Handle(new GetBoardNumbersRequest("brd-none", "7d"), TestContext.Current.CancellationToken);

        Assert.Equal("SND-BOARD-404", read.Error.Code);
    }

    // the card asks for 50,000 events in under 1 s; a clock limit fails on a busy computer, so this pins the work instead: every event is read once, a page at a time
    [Fact]
    public async Task Fifty_thousand_events_are_each_read_once_in_25_pages()
    {
        var w = await Week.Start();
        var events = new List<LedgerEvent>(50_000);
        for (var n = 1; n <= 500; n++)
        {
            events.Add(w.Added(n, events.Count + 1));
            events.Add(w.Started(n, events.Count + 1));
        }

        for (var i = 0; i < 49_000; i++)
        {
            events.Add(w.Stepped((i % 500) + 1, Inv($"step{i / 500}"), events.Count + 1));
        }

        var ledger = new CountingLedger(events);
        var read = await w.Service(ledger).Handle(new GetBoardNumbersRequest(BoardCardsHarness.Work.Value, "7d"), TestContext.Current.CancellationToken);

        Assert.Equal((500, 0), (read.Value.Numbers.Cards, read.Value.Numbers.Repeats.Runs));
        Assert.Equal((25, 50_000), (ledger.Scans, ledger.Handed));
    }

    [Fact]
    public async Task A_since_that_is_no_time_is_refused()
    {
        var w = await Week.Start();

        var read = await w.Service().Handle(new GetBoardNumbersRequest(BoardCardsHarness.Work.Value, "last week"), TestContext.Current.CancellationToken);

        Assert.Equal("SND-CLI-003", read.Error.Code);
    }

    [Theory]
    [InlineData("brd-work --since 24d --public --json", "24d", true)]
    [InlineData("brd-work", "7d", false)]
    public void The_command_reads_its_flags(string line, string since, bool numbersOnly)
    {
        var parsed = BoardNumbersVerb.Parse(line.Split(' '));

        Assert.Equal(("brd-work", since, numbersOnly), (parsed!.Board, parsed.Since, parsed.Public));
    }

    [Theory]
    [InlineData("")]
    [InlineData("brd-work extra")]
    [InlineData("brd-work --since")]
    [InlineData("brd-work --weekly")]
    public void The_command_refuses_what_it_cannot_read(string line) =>
        Assert.Null(BoardNumbersVerb.Parse(line.Split(' ', StringSplitOptions.RemoveEmptyEntries)));

    private static string Inv(FormattableString text) => FormattableString.Invariant(text);

    /// <summary>Records made-up events on the board 'Work' as the control plane does; inside <see cref="Human"/> as a person does.</summary>
    private sealed class Week
    {
        private readonly BoardCardsHarness _h;
        private int _key;

        private Week(BoardCardsHarness h)
        {
            _h = h;
        }

        public static async Task<Week> Start() => new(await BoardCardsHarness.Start());

        public IDisposable Human() => _h.Boards.Human();

        public void Wait(TimeSpan time) => _h.Boards.Slice.Clock.Advance(time);

        public GetBoardNumbersService Service(ILedgerReader? ledger = null) => new(
            _h.Boards.Views.Views, ledger ?? _h.Boards.Slice.Store, _h.Boards.Slice.Events,
            new FixedCallerContextAccessor(A.Caller().Human().Build()), _h.Boards.Slice.Clock);

        public async Task<GetBoardNumbersResponse> Read(bool numbersOnly = false) =>
            (await Service().Handle(new GetBoardNumbersRequest(BoardCardsHarness.Work.Value, "7d", numbersOnly), TestContext.Current.CancellationToken)).Value;

        public Task Add(int card) => Record(EventTypes.BoardCardAdded, NewCard(card));

        public LedgerEvent Added(int card, long at) => Made(EventTypes.BoardCardAdded, NewCard(card), at);

        public LedgerEvent Started(int card, long at) =>
            Made(EventTypes.WorkflowRunStarted, NewRun(card, "build", Inv($"{card}"), "board_binding", "human:cli"), at);

        public LedgerEvent Stepped(int card, string node, long at) => Made(EventTypes.WorkflowNodeStarted, NewStep("build", Inv($"{card}"), node), at);

        public async Task<BoardNumbersFold> Fold()
        {
            var boards = await _h.Boards.Views.Views.List<BoardRow>(ViewNames.Boards, TestContext.Current.CancellationToken);
            var board = boards.Value.Single(b => b.Id == BoardCardsHarness.Work);
            var now = _h.Boards.Slice.Clock.GetUtcNow();
            return new BoardNumbersFold(board, BoardDoneColumn.Of(board.Columns), now.AddDays(-7), now, _h.Boards.Slice.Events);
        }

        private static BoardCardAdded NewCard(int card) =>
            new(Card(card), BoardCardsHarness.Work, "To Do", Inv($"Card {card}"), IssueKey: null, Inv($"acme/app#{card}"));

        private static WorkflowRunStartedPayload NewRun(int card, string workflow, string occurrence, string kind, string by)
        {
            var trigger = $$"""{"kind":"{{kind}}","by":"{{by}}","payload":{"cardId":"{{Card(card).Value}}"} }""";
            return new WorkflowRunStartedPayload(Id(occurrence, workflow), Workflow(workflow), 1, trigger, "service:workflow", WorkflowRunMode.Live);
        }

        private static WorkflowNodeStartedPayload NewStep(string workflow, string occurrence, string node) =>
            new(Id(occurrence, workflow), NodeId.From(node), 0, "service:workflow");

        private LedgerEvent Made<TPayload>(string type, TPayload payload, long at)
        {
            var entry = _h.Boards.Slice.Events.Entry(type, payload, Inv($"w15:made:{at}"));
            return new LedgerEvent(at, 1, entry.Envelope, entry.IdempotencyKey, entry.Item);
        }

        public Task Move(int card, string column) => Record(EventTypes.BoardCardMoved, new BoardCardMoved(Card(card), column, 3));

        public async Task Rename(params (string From, string To)[] changes)
        {
            var renames = changes.ToDictionary(static c => c.From, static c => c.To, StringComparer.Ordinal);
            string[] columns = [.. DefaultBoard.Columns.Select(c => renames.GetValueOrDefault(c, c))];
            await Record(EventTypes.BoardLayoutUpdated, new BoardLayoutUpdated(BoardCardsHarness.Work, Columns: columns, Renames: renames));
            await _h.Boards.CatchUp();
        }

        public Task Archive(int card, string column) => Record(EventTypes.BoardCardMoved, new BoardCardMoved(Card(card), column, 4) { Archived = true });

        // the trigger of a run that a connection's pull request event started, as Sindri writes it; the pull request is acme/app#{number}
        public Task PrEvent(string kind, int number)
        {
            var trigger = Inv($$"""{"kind":"connection_event","event":"{{kind}}","by":"service:poll","repo":"acme/app","number":{{number}},"headSha":"abc"}""");
            return Record(EventTypes.WorkflowRunStarted,
                new WorkflowRunStartedPayload(Id(Inv($"{number}"), "settle"), Workflow("settle"), 1, trigger, "service:workflow", WorkflowRunMode.Live));
        }

        public Task HandsOff(int card) => Record(EventTypes.BoardCardFlagsSet, new BoardCardFlagsSet(Card(card), HandsOff: true, 4));

        public Task Merged(int card) => Record(EventTypes.BoardPrObserved, new BoardPrObserved("acme/app", card, "merged", Inv($"d{card}"), "merged"));

        public Task Run(int card, string workflow, string occurrence, string kind = "board_binding", string by = "human:cli") =>
            Record(EventTypes.WorkflowRunStarted, NewRun(card, workflow, occurrence, kind, by));

        public Task Node(int card, string workflow, string occurrence, string node) =>
            Record(EventTypes.WorkflowNodeStarted, NewStep(workflow, occurrence, node), card);

        public Task Question(int card, string occurrence, string node) =>
            Record(EventTypes.WorkflowQuestion, new WorkflowQuestionPayload(Id(occurrence), NodeId.From(node), "Go?", [], Default: null, TimeoutAt: null, "service:workflow"), card);

        public Task Answer(int card, string occurrence, string node) =>
            Record(EventTypes.WorkflowAnswered, new WorkflowAnsweredPayload(Id(occurrence), NodeId.From(node), "yes", "human:ui"), card);

        public Task Slot(int card, string occurrence, string node, string? waitingOn) => Record(EventTypes.WorkflowNodeAgentChanged,
            new WorkflowNodeAgentChangedPayload(Id(occurrence), NodeId.From(node), 0, "starting", waitingOn, LastTool: null, LastToolAt: null, LaunchId: null, Branch: null, Deadline: null, "service:workflow"), card);

        public Task Continued(string occurrence, string by) => Record(BoardRunContinued.Type, new BoardRunContinued(Id(occurrence), by));

        public Task CancelCommand(string caller) => Record(EventTypes.CommandHandled,
            new CommandHandled(_h.Boards.Slice.Events.CurrentCommandId() ?? CommandId.From(new Guid(1, 0, 0, 0, 0, 0, 0, 0, 0, 0, 0)), ActionId.From("CancelWorkflowRun"), ActionClass.Desk, caller, CommandOutcome.Accepted, Code: null));

        public Task Cancelled(string occurrence, string by = "service:workflow") =>
            Record(EventTypes.WorkflowRunCancelled, new WorkflowRunCancelledPayload(Id(occurrence), Reason: null, by, WorkflowRunMode.Live));

        public Task TakenOver(string occurrence, string node, string by) =>
            Record(EventTypes.WorkflowNodeTakenOver, new WorkflowNodeTakenOverPayload(Id(occurrence), NodeId.From(node), 0, by));

        private static WorkflowId Workflow(string name) => WorkflowId.From("WF-" + Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(name)))[..32]);

        private static BoardCardId Card(int n) => BoardCardId.From(Inv($"card-{n}"));

        private static WorkflowRunId Id(string occurrence, string workflow = "build") => WorkflowRunId.From(Inv($"{workflow}@1:{occurrence}"));

        private Task Record<TPayload>(string type, TPayload payload, int card = 0) => _h.Record(type, payload, Inv($"w15:{type}:{card}:{_key++}"));
    }

    // a ledger of ready-made events that counts what is read from it; the fake store takes minutes to fill with this many
    private sealed class CountingLedger(List<LedgerEvent> events) : ILedgerReader
    {
        public int Scans { get; private set; }

        public int Handed { get; private set; }

        public ValueTask<Result<long>> Head(CancellationToken cancellationToken) => new((Result<long>)events.Count);

        public ValueTask<Result<LedgerScan>> Scan(long sequence, int max, LedgerFilter filter, CancellationToken cancellationToken)
        {
            var page = events.GetRange((int)sequence, Math.Min(max, events.Count - (int)sequence));
            Scans++;
            Handed += page.Count;
            return new((Result<LedgerScan>)new LedgerScan(page, sequence + page.Count));
        }

        public ValueTask<Result<IReadOnlyList<LedgerEvent>>> ReadAfter(long sequence, int max, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LedgerEvent?>> Latest(string type, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LedgerEvent?>> ByKey(string idempotencyKey, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<LedgerEvent?>> LatestByKeyPrefix(string keyPrefix, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
