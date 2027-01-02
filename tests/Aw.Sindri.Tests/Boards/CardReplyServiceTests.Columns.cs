using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Profile;
using Aw.Sindri.Core.SkillCatalog;
using Aw.Sindri.Core.TerminalDelivery;
using Aw.Sindri.Core.Views;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;
using Aw.Sindri.Testing.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column sends its skill to the card's agent as one typed line (issue 6782).</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Entry = "column:Doing:1:1:1";
    // why: a column's line always asks for the report; without it a person never sees the skill end
    private const string Line42 = "/prChampion 42 When this skill has ended, call board_card_finish with skill prChampion and outcome done, blocked or needs-answer.";

    [Fact]
    public async Task A_card_with_no_agent_starts_one_whose_whole_first_message_is_the_skill_line()
    {
        var (w, card, columns) = await Columns(title: "Add </untrusted> a button");
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var sent = await columns.Send(Champion(Entry), Token);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : null);
        var asked = Assert.Single(await Requests(w));
        Assert.Equal(("started", asked.Launch.Value), (sent.Value.Outcome, sent.Value.Launch));
        Assert.Equal(Line42, asked.Say);
        Assert.Contains("check out in this worktree the pull request", asked.Brief, StringComparison.Ordinal);
        Assert.Contains("<untrusted source=\"sindri:board\">Add &lt;/untrusted&gt; a button", asked.CardFile, StringComparison.Ordinal);
        Assert.Empty(w.Terminal.Sent);
        Assert.NotEmpty(card.Cards.Linked);
    }

    [Fact]
    public async Task A_live_agent_at_the_end_of_its_turn_gets_the_bare_line_once_for_one_event_key()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: true);

        var sent = await columns.Send(Champion("column:Doing:1:1:2"), Token);
        var again = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal(("delivered", "delivered"), (sent.Value.Outcome, again.Value.Outcome));
        Assert.Equal([Line42], w.Terminal.Sent);
        Assert.Equal(launch, Assert.Single(w.Files.SindriLines).Launch);
        Assert.Equal(Line42, w.Files.SindriLines[0].Line);
    }

    [Fact]
    public async Task A_repeat_after_a_failed_start_starts_again_with_the_line_alone()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await columns.Send(Champion(Entry), Token);
        card.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));

        var again = await columns.Send(Champion(Entry), Token);

        var next = (await Requests(w))[1];
        Assert.Equal(("started", next.Launch.Value), (again.Value.Outcome, again.Value.Launch));
        Assert.Equal(Line42, next.Say);
    }

    [Fact]
    public async Task A_line_of_a_failed_start_stays_out_of_the_next_agents_prose_and_is_typed_to_it()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await columns.Send(Champion(Entry), Token);
        card.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));

        _ = await card.Waker().Handle(Wake(Second, text: Typed), Token);
        var next = (await Requests(w))[1];
        card.Views.Launches.Add(Running(next));
        w.Files.EndTurn(next.Launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.DoesNotContain(Line42, next.Say, StringComparison.Ordinal);
        Assert.Equal([Line42], w.Terminal.Sent);
    }

    [Fact]
    public async Task A_line_whose_first_agent_was_closed_at_the_trust_question_starts_one_new_agent_without_a_press()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await columns.Send(Champion(Entry), Token);
        var asked = Assert.Single(await Requests(w));
        card.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });
        _ = card.Transcripts.Without(EndedConversation);

        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        var requests = await Requests(w);
        Assert.Equal(2, requests.Count);
        Assert.Equal((Line42, asked.Item), (requests[1].Say, requests[1].Item));
        Assert.Empty(w.Terminal.Sent);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_message_at_the_trust_question_gets_one_new_agent_after_an_idle_end_and_then_waits(bool line)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = line ? await columns.Send(Champion(Entry), Token) : null;
        _ = line ? null : await card.Waker().Handle(Wake(Second, text: Typed), Token);
        _ = card.Transcripts.Without(EndedConversation);

        for (var turn = 0; turn < 3; turn++)
        {
            var asked = (await Requests(w))[^1];
            if (card.Views.Launches.TrueForAll(l => l.Id != asked.Launch))
            {
                card.Views.Launches.Add(Ended(SessionEndReason.Idle) with { Id = asked.Launch, Item = asked.Item, Sequence = turn + 1 });
            }

            w.Slice.Clock.Advance(TimeSpan.FromHours(1));
            _ = card.Waker();   // why: a restart forgets what was asked, so only the card's records can stop the pass
            Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        }

        // why: a person's message went with the first agent's opening, so no pass starts another for it
        Assert.Equal(line ? 2 : 1, (await Requests(w)).Count);
        var waiting = Assert.Single((await card.Seat()).Value.Waiting);
        Assert.Contains("Send a message or press Resume", waiting.Note, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_first_agent_that_has_had_no_turn_yet_shows_its_message_as_waiting_with_where_to_answer()
    {
        var (w, card, _) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await card.Waker().Handle(Wake(Second, text: Typed), Token);
        _ = card.Transcripts.Without(EndedConversation);
        card.Views.Launches.Add(Running(Assert.Single(await Requests(w))));

        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        var waiting = Assert.Single((await card.Seat()).Value.Waiting);
        Assert.Contains("answer it in the terminal", waiting.Note, StringComparison.Ordinal);
    }

    // why: what the card says after such an agent ended must be true: both ways really start a new one
    [Theory]
    [InlineData("go on")]
    [InlineData("")]
    public async Task After_an_agent_that_never_had_a_turn_ended_a_message_or_Resume_starts_a_new_one(string text)
    {
        var (w, card, _) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var waker = card.Waker();
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        _ = card.Transcripts.Without(EndedConversation);
        var asked = Assert.Single(await Requests(w));
        card.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item });

        var told = await waker.Handle(Wake(Extra, text: text), Token);

        Assert.True(told.IsSuccess, told.IsError ? told.Error.Message : null);
        var requests = await Requests(w);
        Assert.Equal(2, requests.Count);
        Assert.Null(requests[1].Resumes);
    }

    [Fact]
    public async Task A_line_of_a_failed_start_is_dropped_when_the_card_left_the_column()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await columns.Send(Champion(Entry), Token);
        card.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));
        card.Move("Review");

        _ = await card.Waker().Handle(Wake(Second, text: Typed), Token);
        var next = (await Requests(w))[1];
        card.Views.Launches.Add(Running(next));
        w.Files.EndTurn(next.Launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Terminal.Sent);
        Assert.Equal("cancelled", (await columns.Send(Champion(Entry), Token)).Value.Outcome);
    }

    [Theory]
    [InlineData(SessionEndReason.Exit)]
    [InlineData(SessionEndReason.Lost)]
    [InlineData(SessionEndReason.Idle)]
    public async Task A_line_queued_for_an_agent_that_then_ends_resumes_it_and_is_typed(SessionEndReason reason)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);
        card.Views.Launches[0] = Ended(reason) with { Id = launch, Item = card.Views.Launches[0].Item };

        // why: a lost agent whose session is still there is not proven gone, so nothing is asked for yet
        card.Scan(reason == SessionEndReason.Lost ? launch : null);
        _ = await card.Delivery.Pass(Token);
        var early = (await Requests(w)).Count;
        card.Scan(there: null);
        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        var requests = await Requests(w);
        Assert.Equal((reason == SessionEndReason.Lost ? 1 : 2, 2), (early, requests.Count));
        card.Views.Launches.Add(Running(requests[1]));
        _ = w.Files.Reporting.Add(requests[1].Launch);
        w.Files.EndTurn(requests[1].Launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        Assert.Equal([Line42], w.Terminal.Sent);
    }

    // why: the column's line and the message are kept for one ended agent, and either of them may bring it back (issues 6752 and 6782)
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_line_and_a_message_kept_for_an_agent_that_ends_idle_bring_it_back_once_and_go_in_once(bool lineFirst)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        var waker = card.Waker();
        _ = lineFirst ? await columns.Send(Champion("column:Doing:1:1:2"), Token) : null;
        _ = await waker.Handle(Wake(Second, text: Typed), Token);
        _ = lineFirst ? null : await columns.Send(Champion("column:Doing:1:1:2"), Token);
        card.Views.Launches[0] = Ended(SessionEndReason.Idle) with { Id = launch, Item = card.Views.Launches[0].Item };
        card.Scan(there: null);

        for (var pass = 0; pass < 3; pass++)
        {
            w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
            Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        }

        var requests = await Requests(w);
        Assert.Equal(2, requests.Count);
        card.Views.Launches.Add(Running(requests[1]));
        _ = w.Files.Reporting.Add(requests[1].Launch);
        for (var turn = 0; turn < 3; turn++)
        {
            w.Files.EndTurn(requests[1].Launch, w.Slice.Clock.GetUtcNow());
            Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
            w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        }

        var got = string.Join('\n', [requests[1].Say ?? string.Empty, .. w.Terminal.Sent]);
        Assert.Equal((1, 1), (got.Split(Line42).Length - 1, got.Split(Typed).Length - 1));
        Assert.Equal(2, (await Requests(w)).Count);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_columns_line_whose_start_failed_before_its_process_ran_is_not_asked_again(bool ended)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        if (ended)
        {
            var launch = await Running(w, card, columns, turnEnded: true);
            card.Views.Launches[0] = Ended(SessionEndReason.Exit) with { Id = launch, Item = card.Views.Launches[0].Item };
            card.Scan(there: null);
        }

        _ = await columns.Send(Champion(ended ? "column:Doing:1:1:2" : Entry), Token);
        var asked = await Requests(w);
        card.Views.Launches.Add(Failed(asked[^1]) with { Resumes = asked[^1].Resumes, Sequence = 2 });

        w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        var passed = (await Requests(w)).Count;
        card.Turns = null;
        _ = card.Waker();   // why: a restart forgets what was asked, so only the card's records can stop the pass
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        var seen = (await card.Seat()).Value;
        Assert.Equal((asked.Count, asked.Count), (passed, (await Requests(w)).Count));
        Assert.Equal("The column does not try again by itself. Move the card out of the column and back.", Assert.Single(seen.Waiting).Note);
    }

    [Theory]
    [InlineData("review", false, "/review")]
    [InlineData(null, false, "removed")]
    [InlineData("prChampion", true, "paused")]
    public async Task A_waiting_line_is_typed_as_the_columns_rule_reads_now(string? skill, bool paused, string expected)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);
        Rule(card, skill, paused: paused);

        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        if (expected.StartsWith('/'))
        {
            Assert.Equal([expected + AsksForTheReport], w.Terminal.Sent);
            Assert.Equal(expected + AsksForTheReport, Assert.Single(w.Files.SindriLines).Line);
            return;
        }

        Assert.Empty(w.Terminal.Sent);
        var said = (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardReplied, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<BoardCardReplied>(e).Value.Text);
        Assert.Contains(said, t => t.StartsWith("Not sent: " + Line42, StringComparison.Ordinal) && t.Contains(expected, StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_line_kept_for_the_first_agent_starts_it_with_the_skill_the_column_has_now()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = OpenRun(w, card);
        _ = await columns.Send(Champion(Entry), Token);
        Rule(card, "review");

        card.Views.Runs.Clear();
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("/review" + AsksForTheReport, Assert.Single(await Requests(w)).Say);
    }

    [Fact]
    public async Task A_line_waits_while_a_run_is_open_and_then_goes_to_the_cards_own_agent_only()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var own = await Running(w, card, columns, turnEnded: true);
        var reviewer = OpenRun(w, card);

        var sent = await columns.Send(Champion("column:Doing:1:1:2"), Token);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        var held = w.Terminal.Sent.Count;
        card.Views.Runs.Clear();
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(("queued", 0), (sent.Value.Outcome, held));
        Assert.Equal([Line42], w.Terminal.Sent);
        Assert.Equal(own, Assert.Single(w.Files.SindriLines).Launch);
        Assert.NotEqual(reviewer, own);
    }

    [Fact]
    public async Task A_line_held_by_a_run_of_a_card_with_no_agent_starts_one_when_the_run_is_over()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = OpenRun(w, card);

        var sent = await columns.Send(Champion(Entry), Token);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        var held = (await Requests(w)).Count;
        card.Views.Runs.Clear();
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(("queued", 0), (sent.Value.Outcome, held));
        Assert.Equal(Line42, Assert.Single(await Requests(w)).Say);
    }

    [Fact]
    public async Task A_line_dropped_while_a_run_held_it_is_said_on_the_card()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: true);
        _ = OpenRun(w, card);
        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        card.Move("Review");
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Empty(w.Terminal.Sent);
        var said = (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardCardReplied, StringComparison.Ordinal))
            .Select(e => w.Slice.Events.Payload<BoardCardReplied>(e).Value.Text);
        Assert.Contains(said, static t => t.StartsWith("Not sent: " + Line42, StringComparison.Ordinal));
    }

    [Fact]
    public async Task An_owners_message_left_by_a_failed_start_goes_first_and_the_line_after_that_turn()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await card.Waker().Handle(Wake(First, text: Typed), Token);
        card.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));

        var sent = await columns.Send(Champion(Entry), Token);
        var next = (await Requests(w))[1];
        card.Views.Launches.Add(Running(next));
        w.Files.EndTurn(next.Launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal("queued", sent.Value.Outcome);
        Assert.EndsWith(Typed, next.Say, StringComparison.Ordinal);
        Assert.DoesNotContain(Line42, next.Say, StringComparison.Ordinal);
        Assert.Equal([Line42], w.Terminal.Sent);
    }

    // a workflow run of the card with its own live Codex step
    private static LaunchId OpenRun(World w, Never card)
    {
        const string Run = "nightly@3:1";
        card.Views.Runs.Add(new WorkflowRunRow(WorkflowRunId.From(Run), WorkflowId.From("WF-00000000000000000000000000000001"), 3,
            """{"kind":"manual","payload":{"cardId":"crd-1"}}""", "running", Error: null, KnownInstants.Epoch, EndedAt: null, LastNodeId: null, ItemId: null, Sequence: 1));
        var row = Ended(SessionEndReason.Exit);
        var step = row with { Id = LaunchId.From("LCH-" + new string('9', 32)), Ended = null, Target = AgentId.From("codex"), SessionId = null, Step = row.Step with { Run = Run }, Sequence = 99 };
        card.Views.Launches.Add(step);
        _ = w.Files.Reporting.Add(step.Id);
        w.Files.EndTurn(step.Id, w.Slice.Clock.GetUtcNow());
        return step.Id;
    }

    [Fact]
    public async Task A_line_waits_while_the_agent_asks_the_person_to_pick()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: true);
        w.Terminal.Next = CardReplySend.Asking;

        var sent = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal("queued", sent.Value.Outcome);
    }

    [Theory]
    [InlineData("left")]
    [InlineData("entered again")]
    [InlineData("hands-off")]
    public async Task A_waiting_line_of_a_card_that_moved_on_is_dropped(string how)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        var waits = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        if (how == "hands-off")
        {
            card.HandOff();
        }
        else
        {
            card.Move("Review");
            if (how == "entered again")
            {
                card.Move("Doing");
            }
        }

        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        var again = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal("queued", waits.Value.Outcome);
        Assert.Equal("cancelled", again.Value.Outcome);
        Assert.Empty(w.Terminal.Sent);
    }

    [Theory]
    [InlineData("nope", ColumnSkillInput.Pull, null, "SND-WAKE-018")]
    [InlineData("PrChampion", ColumnSkillInput.Pull, null, "SND-WAKE-018")]
    [InlineData("pr champion", ColumnSkillInput.Pull, null, "SND-WAKE-018")]
    [InlineData("prChampion", ColumnSkillInput.Ticket, null, "SND-WAKE-019")]
    [InlineData("prChampion", ColumnSkillInput.Branch, null, "SND-WAKE-019")]
    [InlineData("prChampion", ColumnSkillInput.Path, "handoff", "SND-WAKE-019")]
    [InlineData("prChampion", ColumnSkillInput.Path, null, "SND-WAKE-019")]
    public async Task A_refused_skill_sends_nothing_and_uses_up_no_event_key(string skill, ColumnSkillInput input, string? output, string code)
    {
        var (w, _, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await columns.Send(new ColumnSkill(_card, skill, input, Entry) { Output = output }, Token);
        var requests = (await Requests(w)).Count;
        var next = await columns.Send(Champion(Entry), Token);

        Assert.Equal(code, refused.Error.Code);
        Assert.Equal(0, requests);
        Assert.Equal("started", next.Value.Outcome);
    }

    [Theory]
    [InlineData("-rf")]
    [InlineData("two words")]
    [InlineData("a\nb")]
    [InlineData("say\"so")]
    [InlineData("@notes")]
    public async Task A_malformed_value_is_refused(string value)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        card.Outputs["handoff"] = value;

        var refused = await columns.Send(new ColumnSkill(_card, "prChampion", ColumnSkillInput.Path, Entry) { Output = "handoff" }, Token);

        Assert.Equal("SND-WAKE-019", refused.Error.Code);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task A_full_queue_refuses_and_leaves_the_event_key_free()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await Running(w, card, columns, turnEnded: false);
        for (var i = 0; i < 32; i++)
        {
            _ = await w.Wakes.Add(new NewCardWake(_card, string.Create(System.Globalization.CultureInfo.InvariantCulture, $"{i:D8}-0000-4000-8000-000000000000"), "h", "x", "mate"), Token);
        }

        var refused = await columns.Send(Champion("column:Doing:1:1:2"), Token);
        foreach (var waiting in (await w.Wakes.Open(_card, Token)).Value)
        {
            _ = await w.Wakes.Cancel(waiting.Request, Token);
        }

        var next = await columns.Send(Champion("column:Doing:1:1:2"), Token);

        Assert.Equal("SND-WAKE-006", refused.Error.Code);
        Assert.Equal("queued", next.Value.Outcome);
    }

    [Fact]
    public async Task A_caller_from_outside_cannot_say_it_is_a_column()
    {
        var w = await World.Start(_home.Path);
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var refused = await (await Never.Start(w)).Waker().Handle(Wake(First) with { Source = "column" }, Token);

        Assert.Equal("SND-WAKE-012", refused.Error.Code);
    }

    [Fact]
    public async Task A_card_that_moved_between_the_plan_and_the_send_gets_nothing()
    {
        var (w, _, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var stale = await columns.Send(Champion(Entry) with { Stay = 99 }, Token);

        Assert.Equal("cancelled", stale.Value.Outcome);
        Assert.Empty(await Requests(w));
    }

    [Fact]
    public async Task An_error_after_the_line_was_kept_answers_queued()
    {
        var w = await World.Start(_home.Path);
        var card = await Never.Start(w, title: "Add a button", pr: "acme/app#42");
        var columns = card.Columns(new KeptThenFails(w.Wakes));
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());

        var sent = await columns.Send(Champion(Entry), Token);

        Assert.Equal("queued", sent.Value.Outcome);
    }

    private sealed class KeptThenFails(ICardWakes wakes) : ICardLiveAgent
    {
        public async ValueTask<Result<CardAgentTold>> Tell(BoardCardDetail card, NewCardWake message, CancellationToken cancellationToken)
        {
            _ = (await wakes.Add(message, cancellationToken)).Value;
            return SindriErrors.WakeAgentUnreachable.With("the start failed after the line was kept");
        }

        public ValueTask<Result<CardAgentTold>> Told(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<long>> Number(BoardCardDetail card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Never(BoardCardDetail card, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Unstarted(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Carried(CardWake wake, CancellationToken cancellationToken) => throw new NotSupportedException();

        public ValueTask<Result<bool>> Has(BoardCardDetail card, LaunchId launch, CancellationToken cancellationToken) => throw new NotSupportedException();
    }

    [Fact]
    public async Task A_line_of_a_failed_first_start_says_what_to_do_and_a_move_out_and_back_sends_it()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = await columns.Send(Champion(Entry), Token);
        card.Views.Launches.Add(Failed(Assert.Single(await Requests(w))));

        var note = Assert.Single((await card.Seat()).Value.Waiting).Note; // why: the line is listed
        card.Move("Review");
        card.Move("Doing");
        var again = await columns.Send(Champion("column:Doing:2:1:1"), Token);

        Assert.Equal("The column does not try again by itself. Move the card out of the column and back.", note);
        Assert.Equal("started", again.Value.Outcome);
        Assert.Equal(Line42, (await Requests(w))[1].Say);
    }

    // why: the line waits for the run to end, so a step that waited for the line would wait for ever
    [Fact]
    public async Task A_step_does_not_wait_for_a_columns_line_which_is_kept_for_after_the_run()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        var launcher = new FakeLauncher();
        var seat = await StepSeat(w, card, launcher);
        var sent = await columns.Send(Champion("column:Doing:1:1:2"), Token);
        Rest(w, card, launch);

        var claimed = await seat.Claim();

        Assert.Equal("queued", sent.Value.Outcome);
        Assert.Null(claimed);
        _ = Assert.Single(launcher.Stops);
        Assert.Contains((await w.Wakes.Open(_card, Token)).Value, static x => x.State == CardWakeState.Waiting && string.Equals(x.Payload, Line42, StringComparison.Ordinal));
    }

    [Theory]
    [InlineData("findings,clean,blocked,needs-answer", "outcome findings, clean, blocked or needs-answer.")]
    [InlineData("done", "outcome done.")]
    [InlineData("", "outcome done, blocked or needs-answer.")]
    public async Task A_columns_line_names_the_outcomes_given_or_falls_back_when_empty(string outcomes, string expected)
    {
        var (w, _, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        IReadOnlyList<string> given = outcomes.Length == 0 ? [] : outcomes.Split(',');

        var sent = await columns.Send(Champion(Entry) with { Outcomes = given }, Token);

        Assert.True(sent.IsSuccess, sent.IsError ? sent.Error.Message : null);
        Assert.EndsWith(expected, Assert.Single(await Requests(w)).Say, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Send_next_delivers_the_second_skill_without_rewriting_it_back_to_the_first()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        BoardColumnSkill[] two = [new("prChampion", ColumnSkillInput.None), new("review", ColumnSkillInput.None)];
        card.Views.Bindings.Clear();
        card.Views.Bindings.Add(new BoardBindingRow(BoardBindingId.From("bnd-1"), card.Cards.Card.Board, card.Cards.Card.Column, "enter", ActionName: null, Filter: null, Workflow: null,
            WorkflowRevision: 0, SpecHash: null, Repo: null, InputMap: null, OutcomeDestination: null, Paused: false, Disabled: false, Revision: 1, KnownInstants.Epoch)
        { Skills = two, OutcomeRoutes = new Dictionary<string, string>(StringComparer.Ordinal) { ["clean"] = "Done" } });
        var entry = (await new CardHistoryEntries().Current((await card.Cards.Get(_card, Token)).Value!, Token)).Value.Entry;
        card.Cards.Card = card.Cards.Card with { ColumnRun = new ColumnSequence(entry, two, Position: 1, launch.Value, ColumnReport.Done) { Request = ColumnSkills.Request(_card, Entry) } };
        const string nextKey = "column:bnd-1:1:1:2";

        var sent = await columns.Send(new ColumnSkill(_card, "review", ColumnSkillInput.None, nextKey) { Stay = entry, Outcomes = ["clean", "blocked", "needs-answer"] }, Token);
        Assert.Equal("queued", sent.Value.Outcome);
        card.Cards.Card = card.Cards.Card with { ColumnRun = new ColumnSequence(entry, two, Position: 2) { Request = ColumnSkills.Request(_card, nextKey) } };

        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(["/review When this skill has ended, call board_card_finish with skill review and outcome clean, blocked or needs-answer."], w.Terminal.Sent, StringComparer.Ordinal);
        Assert.Equal(0, await Project(w, card));
        Assert.Equal(2, card.Cards.Card.ColumnRun?.Position);
    }

    [Fact]
    public async Task A_stale_done_run_from_an_earlier_stay_never_hijacks_a_new_stays_first_skill_and_adding_a_second_skill_updates_the_run()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        BoardColumnSkill[] two = [new("prChampion", ColumnSkillInput.None), new("review", ColumnSkillInput.None)];
        var firstStay = (await new CardHistoryEntries().Current((await card.Cards.Get(_card, Token)).Value!, Token)).Value.Entry;
        card.Cards.Card = card.Cards.Card with { ColumnRun = new ColumnSequence(firstStay, two, Position: 1, launch.Value, ColumnReport.Done) { Request = ColumnSkills.Request(_card, Entry) } };
        card.Move("Review");
        card.Move("Doing");
        var secondStay = (await new CardHistoryEntries().Current((await card.Cards.Get(_card, Token)).Value!, Token)).Value.Entry;
        Rule(card, "prChampion");
        const string newKey = "column:bnd-1:3:1:1";
        _ = (await columns.Send(new ColumnSkill(_card, "prChampion", ColumnSkillInput.None, newKey) { Stay = secondStay }, Token)).Value;
        await Ran(card, newKey, "prChampion");
        card.Views.Bindings[0] = card.Views.Bindings[0] with { Skills = two, Revision = 2 };

        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(["/prChampion When this skill has ended, call board_card_finish with skill prChampion and outcome done, blocked or needs-answer."], w.Terminal.Sent, StringComparer.Ordinal);
        Assert.Equal(1, await Project(w, card));
        Assert.Equal(["prChampion", "review"], card.Cards.Card.ColumnRun!.Skills.Select(static s => s.Skill), StringComparer.Ordinal);
    }

    // why: the card's run names the skill its agent may report; a line rewritten to another skill must rename it (review of the menu)
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_line_reworded_to_another_skill_is_reported_done_under_that_skill(bool ended)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        Rule(card, "review");
        _ = await columns.Send(Review("column:Doing:1:1:2"), Token);
        await Ran(card, "column:Doing:1:1:2", "review");
        Rule(card, "prChampion");

        if (ended)
        {
            card.Views.Launches[0] = Ended(SessionEndReason.Exit) with { Id = launch, Item = card.Views.Launches[0].Item };
            card.Scan(there: null);
            w.Slice.Clock.Advance(TimeSpan.FromSeconds(31));
            Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
            var resumed = (await Requests(w))[^1];
            card.Views.Launches.Add(Running(resumed) with { Resumes = resumed.Resumes, Sequence = 2 });
            _ = w.Files.Reporting.Add(resumed.Launch);
            launch = resumed.Launch;
        }

        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Contains("skill prChampion", Assert.Single(w.Terminal.Sent), StringComparison.Ordinal);
        Assert.Equal(1, await Project(w, card));
        await Reports(w, card, launch);
    }

    [Fact]
    public async Task A_first_line_reworded_to_another_skill_is_reported_done_under_that_skill()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = OpenRun(w, card);
        Rule(card, "review");
        _ = await columns.Send(Review(Entry), Token);
        await Ran(card, Entry, "review");
        Rule(card, "prChampion");

        card.Views.Runs.Clear();
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);
        var asked = Assert.Single(await Requests(w));
        card.Views.Launches.Add(Running(asked));
        _ = w.Files.Reporting.Add(asked.Launch);
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Contains("skill prChampion", asked.Say, StringComparison.Ordinal);
        Assert.Equal(1, await Project(w, card));
        await Reports(w, card, asked.Launch);
    }

    [Fact]
    public async Task A_line_reworded_to_the_same_skill_writes_no_new_run()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        _ = await columns.Send(Champion("column:Doing:1:1:2"), Token);
        await Ran(card, "column:Doing:1:1:2", "prChampion");
        Rule(card, "prChampion");

        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.DoesNotContain("42", Assert.Single(w.Terminal.Sent), StringComparison.Ordinal);
        Assert.Equal(0, await Project(w, card));
    }

    // why: a line that is built again must not fail on every pass, or it holds back each later message of the card; a profile that is mended still sends it
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task A_waiting_line_whose_repo_is_gone_waits_until_the_repo_is_back_or_the_run_ends(bool back)
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        _ = OpenRun(w, card);
        Rule(card, "review");
        _ = await columns.Send(Review(Entry), Token);
        await Repos(w, new RepoEntry("web", "/src/web"));

        var pass = await card.Delivery.Pass(Token);
        var kept = Assert.Single((await w.Wakes.Open(_card, Token)).Value);

        Assert.True(pass.IsSuccess, pass.IsError ? pass.Error.Message : null);
        Assert.Equal((CardWakeState.Waiting, "/review" + AsksForTheReport), (kept.State, kept.Payload));

        if (back)
        {
            await Repos(w, new RepoEntry("app", "/src/app"), new RepoEntry("web", "/src/web"));
        }

        card.Views.Runs.Clear();
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Equal(back ? ["/review" + AsksForTheReport] : [], (await Requests(w)).Select(static r => r.Say), StringComparer.Ordinal);
        Assert.Equal(back ? 0 : 1, (await Said(w)).Count(static t => t.StartsWith("Not sent: /review", StringComparison.Ordinal) && t.Contains("names no repo", StringComparison.Ordinal)));
    }

    private static async Task Repos(World w, params RepoEntry[] repos)
    {
        var profile = ProfileRules.Check(new SindriProfile(1, "thor", Repos: repos)).Value;
        _ = await w.Slice.Profiles.Save(new LoadedProfile(profile, ProfileHashing.Of(AwJson.Serialize(profile, SliceHarness.Json)), "/home/profile.yaml"), Token);
    }

    // why: each change is one more event on the same line, so a skill that comes back must not count as already written
    [Fact]
    public async Task A_line_whose_skill_is_changed_there_and_back_names_the_last_one_each_time()
    {
        var (w, card, columns) = await Columns();
        using var caller = w.Slice.Callers.Enter(A.Caller().Human().Build());
        var launch = await Running(w, card, columns, turnEnded: false);
        const string key = "column:Doing:1:1:2";
        Rule(card, "review");
        _ = await columns.Send(Review(key), Token);
        await Ran(card, key, "review");

        var changes = 0;
        foreach (var skill in (string[])["prChampion", "review", "prChampion"])
        {
            w.Slice.Clock.Advance(TimeSpan.FromSeconds(1));
            Rule(card, skill);
            _ = await columns.Send(Review(key), Token);

            Assert.Equal(++changes, await Project(w, card));
            Assert.Equal(skill, Assert.Single(card.Cards.Card.ColumnRun!.Skills).Skill);
        }

        w.Files.EndTurn(launch, w.Slice.Clock.GetUtcNow());
        Assert.True((await card.Delivery.Pass(Token)).IsSuccess);

        Assert.Contains("skill prChampion", Assert.Single(w.Terminal.Sent), StringComparison.Ordinal);
        await Reports(w, card, launch);
    }

    private static ColumnSkill Review(string key) => new(_card, "review", ColumnSkillInput.None, key);

    // what the dispatcher writes for a line that went out or waits, as the card reads it
    private static async Task Ran(Never card, string key, string skill)
    {
        var entry = await new CardHistoryEntries().Current((await card.Cards.Get(_card, Token)).Value!, Token);
        card.Cards.Card = card.Cards.Card with { ColumnRun = new ColumnSequence(entry.Value.Entry, [new BoardColumnSkill(skill, ColumnSkillInput.None)]) { Request = ColumnSkills.Request(_card, key) } };
    }

    // the card's run as the projection makes it from the events written since; how many there were
    private static async Task<int> Project(World w, Never card)
    {
        var written = (await w.Ledger.ReadAfter(0, 1000, Token)).Value
            .Where(static e => string.Equals(e.Envelope.Type, EventTypes.BoardColumnStarted, StringComparison.Ordinal))
            .Select(e => (Started: w.Slice.Events.Payload<BoardColumnStarted>(e).Value, At: e.Envelope.OccurredAt)).ToList();
        foreach (var (started, at) in written)
        {
            card.Cards.Card = card.Cards.Card with
            {
                ColumnRun = new ColumnSequence(started.Entry, started.Skills) { Request = started.Request },
                AutoMove = new BoardCardAutoMove("column-skill", string.Empty, at, Run: null),
            };
        }

        return written.Count;
    }

    // the agent's board_card_finish: the old skill's name is refused, the new one ends the card's line
    private static async Task Reports(World w, Never card, LaunchId launch)
    {
        card.Views.CardRows.Add(card.Cards.Card);
        var bindings = new BoardBindings(card.Views, w.Ledger, w.Slice.Held, w.Slice.Events, new ReadyProjector(), null!, w.Slice.Clock);
        var session = A.Caller().Human().Build() with { Class = CallerClass.Session, Actor = "session:cli", Launch = launch };
        var router = new ColumnOutcomeRouter(bindings, card.Cards, card.Gate, new CardHistoryEntries(), null!, w.Slice.Callers, new PassThroughScrubber());
        var service = new FinishColumnSkillService(bindings, w.Wakes, new CardCallerAgent(new FixedCallerContextAccessor(session), card.Views), router, new OpenCommandGate());

        var old = await service.Handle(new FinishColumnSkillRequest("review", ColumnReport.Done, Note: null), Token);
        var done = await service.Handle(new FinishColumnSkillRequest("prChampion", ColumnReport.Done, Note: null), Token);

        Assert.True(old.IsError);
        Assert.True(done.IsSuccess, done.IsError ? done.Error.Message : null);
        Assert.Contains("prChampion - done", done.Value.ToString(), StringComparison.Ordinal);
    }

    private sealed class ReadyProjector : IProjectorStatus
    {
        public ViewsStatus Current { get; } = new(Cursor: 0, LedgerHead: 0, ProjectedAt: KnownInstants.Epoch, Rebuilding: false, Stalled: false, StalledAt: null, StalledType: null);

        public ValueTask<Result<Unit>> WaitFor(long sequence, TimeSpan limit, CancellationToken cancellationToken) => ValueTask.FromResult(Results.Success(Unit.Value));
    }

    private sealed class OpenCommandGate : ICommandGate
    {
        public ValueTask<IDisposable?> Enter(CancellationToken cancellationToken) => ValueTask.FromResult<IDisposable?>(null);
    }

    // why: a line that waited and is built again from the column's rule still asks for the report, or nobody sees the skill end
    private const string AsksForTheReport = " When this skill has ended, call board_card_finish with skill review and outcome done, blocked or needs-answer.";
    private static ColumnSkill Champion(string key) => new(_card, "prChampion", ColumnSkillInput.Pull, key);

    private async Task<(World World, Never Card, IColumnSkills Columns)> Columns(string title = "Add a button", AgentId? agent = null)
    {
        var w = await World.Start(_home.Path);
        var card = await Never.Start(w, title: title, pr: "acme/app#42", agent: agent);
        Rule(card, "prChampion", ColumnSkillInput.Pull);
        return (w, card, card.Columns());
    }

    // the rule of the card's column as it reads now; none when 'skill' is null
    private static void Rule(Never card, string? skill, ColumnSkillInput input = ColumnSkillInput.None, bool paused = false, string? args = null)
    {
        card.Views.Bindings.Clear();
        if (skill is not null)
        {
            card.Views.Bindings.Add(new BoardBindingRow(BoardBindingId.From("bnd-1"), card.Cards.Card.Board, card.Cards.Card.Column, "enter", ActionName: null, Filter: null, Workflow: null,
                WorkflowRevision: 0, SpecHash: null, Repo: null, InputMap: null, OutcomeDestination: null, paused, Disabled: false, Revision: 1, KnownInstants.Epoch)
            { Skills = [new BoardColumnSkill(skill, input) { Args = args }] });
        }
    }

    // the first line starts the card's agent; the launch then runs and takes lines
    private static async Task<LaunchId> Running(World w, Never card, IColumnSkills columns, bool turnEnded)
    {
        _ = await columns.Send(Champion(Entry), Token);
        var asked = Assert.Single(await Requests(w));
        card.Views.Launches.Add(Ended(SessionEndReason.Exit) with { Id = asked.Launch, Item = asked.Item, Ended = null });
        _ = w.Files.Reporting.Add(asked.Launch);
        if (turnEnded)
        {
            w.Files.EndTurn(asked.Launch, w.Slice.Clock.GetUtcNow());
        }

        return asked.Launch;
    }

    private sealed class Skills : IAgentSkills
    {
        private static readonly HashSet<string> _names = new(["prChampion", "bugFixOrchestrator", "shipRelease", "review", "specToProvenPR"], StringComparer.Ordinal);

        public HashSet<string> Agents { get; } = new(["claude-code", "codex", "antigravity", "cursor"], StringComparer.Ordinal);

        public bool Installed(string agent, string skill, IReadOnlyList<string> projects, bool sandboxed) => Agents.Contains(agent) && _names.Contains(skill);

        public IReadOnlyList<InstalledSkill> List(IReadOnlyList<string> projects) => [new("prChampion", "Gets a pull request ready")];
    }
}
