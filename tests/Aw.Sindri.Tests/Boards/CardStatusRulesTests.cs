using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.CardContracts;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Launch;

namespace Aw.Sindri.Tests.Boards;

/// <summary>The table of seam A: one case per row, and which row wins when two fit.</summary>
public sealed class CardStatusRulesTests
{
    private static readonly DateTimeOffset _changed = DateTimeOffset.UnixEpoch.AddDays(1);
    private static readonly DateTimeOffset _started = _changed.AddHours(1);
    private static readonly DateTimeOffset _stepStarted = _changed.AddHours(2);
    private static readonly DateTimeOffset _ended = _changed.AddHours(3);

    private static readonly string[] _over = ["succeeded", "failed", "cancelled"];

    private static readonly CardFacts _quiet = new(HandsOff: false, Asking: false, AtWork: false, Run: null, Finished: false, Shipped: false, Merged: false);

    private static BoardCardRunSummary Run(string status, string? current = "Build") =>
        new(WorkflowRunId.From("idea-to-shipped@1:1"), "idea-to-shipped", status, Error: null, _started, _over.Contains(status, StringComparer.Ordinal) ? _ended : null)
        {
            CurrentStepId = current is null ? null : NodeId.From("build"),
            CurrentStepTitle = current,
            CurrentStepStartedAt = current is null ? null : _stepStarted,
            Steps =
            [
                new(NodeId.From("design"), "Design", "succeeded"),
                new(NodeId.From("plan"), "Plan", "succeeded"),
                new(NodeId.From("build"), "Build", status),
                new(NodeId.From("review"), "Review", "pending"),
            ],
        };

    private static string Told(CardFacts facts)
    {
        var status = CardStatusRules.Of(facts);
        return $"{status.Word}|{status.Tone}|{status.Line}|{status.NeedsYou}";
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("stopped", "Stopped|Quiet|Stopped · Stopped at Review the plan.|False")]
    [InlineData("nothing", "Idle|Quiet|Nothing to do · Stopped at Review the plan.|False")]
    [InlineData("later", "Idle|Quiet|Ended · Stopped at Review the plan.|False")]
    public void A_run_that_did_not_do_the_work_says_so_and_never_done(string kind, string told) =>
        Assert.Equal(told, Told(_quiet with { Run = Run("succeeded") with { Outcome = new RunOutcome(kind, "Stopped at Review the plan.", "person") } }));

    [Fact, Trait("Lane", "unit")]
    public void A_hands_off_card_is_the_persons_work_whatever_else_is_true() =>
        Assert.Equal("HandsOff|Quiet|Hands-off · you do this one|False", Told(_quiet with { HandsOff = true, Asking = true, AtWork = true, Run = Run("running"), Finished = true }));

    [Fact, Trait("Lane", "unit")]
    public void An_open_question_needs_you_before_the_agent_that_still_works() =>
        Assert.Equal("NeedsYou|Waiting|Needs you · step 3 of 4|True", Told(_quiet with { Asking = true, AtWork = true, Run = Run("running") }));

    [Fact, Trait("Lane", "unit")]
    public void A_card_whose_agent_waits_for_a_slot_says_its_place_until_something_runs()
    {
        var queued = _quiet with { QueuedLine = "Queued (slot 2 of 7)", QueuedSince = _changed };

        Assert.Equal("Waiting|Quiet|Queued (slot 2 of 7)|False", Told(queued));
        Assert.Equal(_changed, CardStatusRules.Of(queued).Since);
        Assert.Equal("Waiting|Quiet|Queued (slot 2 of 7)|False", Told(queued with { Run = Run("failed") }));
        Assert.StartsWith("Running|", Told(queued with { AtWork = true }), StringComparison.Ordinal);
        Assert.StartsWith("HandsOff|", Told(queued with { HandsOff = true }), StringComparison.Ordinal);
    }

    private static BoardCardRunSummary SeatWaiting() =>
        Run("running") with { SeatWait = new BoardCardSeatWait(CardWaits.Turn, _stepStarted) };

    [Fact, Trait("Lane", "unit")]
    public void A_step_that_waits_while_nobody_works_is_the_line() =>
        Assert.Equal($"Waiting|Quiet|{CardWaits.Turn}|False", Told(_quiet with { Run = SeatWaiting() }));

    [Fact, Trait("Lane", "unit")]
    public void A_step_that_waits_while_the_cards_agent_works_leaves_the_line_to_the_agent() =>
        Assert.Equal("Running|Active|Running|False", Told(_quiet with { AtWork = true, Run = SeatWaiting() }));

    [Theory, Trait("Lane", "unit")]
    [InlineData("Build")]
    [InlineData(null)]
    public void A_step_that_waits_for_a_step_of_its_own_run_leaves_the_card_the_step_at_work(string? other) =>
        Assert.Equal(
            "Running|Active|Build · step 3 of 4|False",
            Told(_quiet with { AtWork = true, Run = Run("running") with { SeatWait = new BoardCardSeatWait(CardWaits.OtherStep(other), _stepStarted) } }));

    [Fact, Trait("Lane", "unit")]
    public void An_agent_that_asks_wins_over_the_step_that_waits() =>
        Assert.Equal("NeedsYou|Waiting|Needs you · step 3 of 4|True", Told(_quiet with { Asking = true, AtWork = true, Run = SeatWaiting() }));

    [Fact, Trait("Lane", "unit")]
    public void A_question_without_a_step_is_the_line() =>
        Assert.Equal("NeedsYou|Waiting|Needs you · Which database?|True", Told(_quiet with { Run = Run("waiting", current: null) with { WaitingQuestion = "Which database?", Steps = null } }));

    [Fact, Trait("Lane", "unit")]
    public void A_question_with_control_characters_is_one_clean_line_of_at_most_90_characters()
    {
        var question = "Which\r\ndatabase\t\u001b[31m\u202e should " + new string('x', 200);

        var line = CardStatusRules.Of(_quiet with { Run = Run("waiting", current: null) with { WaitingQuestion = question, Steps = null } }).Line;

        Assert.Equal(CardStatusRules.LineMax, line.Length);
        Assert.StartsWith("Needs you · Which database [31m should xxx", line, StringComparison.Ordinal);
        Assert.EndsWith("x…", line, StringComparison.Ordinal);
        Assert.DoesNotContain(line, static c => char.IsControl(c) || c == '\u202e');
    }

    [Fact, Trait("Lane", "unit")]
    public void A_cut_line_never_splits_a_surrogate_pair()
    {
        var question = new string('x', CardStatusRules.LineMax - "Needs you · ".Length - 2) + "\U0001F600tail";

        var line = CardStatusRules.Of(_quiet with { Run = Run("waiting", current: null) with { WaitingQuestion = question, Steps = null } }).Line;

        Assert.EndsWith("x…", line, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_run_whose_agent_asks_without_words_needs_you() =>
        Assert.Equal("NeedsYou|Waiting|Needs you · step 3 of 4|True", Told(_quiet with { Run = Run("waiting") with { AsksOwner = true } }));

    [Fact, Trait("Lane", "unit")]
    public void A_working_step_is_running_with_its_place_and_counts_from_its_start()
    {
        var status = CardStatusRules.Of(_quiet with { AtWork = true, Run = Run("running") });

        Assert.Equal((CardStatusWord.Running, CardStatusTone.Active, "Build · step 3 of 4", (DateTimeOffset?)_stepStarted), (status.Word, status.Tone, status.Line, status.Since));
        Assert.Equal(("Build", 3, 4), (status.Stage, status.Step, status.Steps));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_live_run_is_running_before_any_session_is_seen() =>
        Assert.StartsWith("Running|Active|", Told(_quiet with { Run = Run("running") }), StringComparison.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void A_queued_run_waits_and_counts_no_time()
    {
        var status = CardStatusRules.Of(_quiet with { Run = Run("queued", current: null) });

        Assert.Equal((CardStatusWord.Waiting, CardStatusTone.Quiet, "Waiting for its turn: the workflow is working on another card"), (status.Word, status.Tone, status.Line));
        Assert.Null(status.Since);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_question_counts_from_when_it_was_asked_not_from_the_step_that_asks()
    {
        var status = CardStatusRules.Of(_quiet with { Asking = true, AskingSince = _changed, Run = Run("waiting") with { AsksOwner = true } });

        Assert.Equal((CardStatusWord.NeedsYou, (DateTimeOffset?)_changed), (status.Word, status.Since));
    }

    [Fact, Trait("Lane", "unit")]
    public void An_agent_at_work_with_no_live_run_is_running_and_names_no_old_step()
    {
        var status = CardStatusRules.Of(_quiet with { AtWork = true, Run = Run("failed"), WorkingSince = _changed });

        Assert.Equal((CardStatusWord.Running, "Running", (DateTimeOffset?)_changed), (status.Word, status.Line, status.Since));
        Assert.Null(status.Stage);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_run_that_waits_on_something_outside_is_waiting() =>
        Assert.Equal("Waiting|Quiet|Waiting · Build|False", Told(_quiet with { Run = Run("waiting") }));

    [Fact, Trait("Lane", "unit")]
    public void A_shipped_card_is_shipped_and_never_failed() =>
        Assert.Equal("Shipped|Ok|Shipped|False", Told(_quiet with { Finished = true, Shipped = true, Merged = true, Run = Run("failed") }));

    [Theory, Trait("Lane", "unit")]
    [InlineData(true, "Merged|Quiet|Merged · not shipped yet|False")]
    [InlineData(false, "Done|Quiet|Done|False")]
    public void A_done_card_with_a_failed_last_run_is_never_failed(bool merged, string expected) =>
        Assert.Equal(expected, Told(_quiet with { Finished = true, Merged = merged, Run = Run("failed") }));

    [Fact, Trait("Lane", "unit")]
    public void A_done_card_whose_agent_still_works_is_running() =>
        Assert.StartsWith("Running|", Told(_quiet with { Finished = true, AtWork = true }), StringComparison.Ordinal);

    [Fact, Trait("Lane", "unit")]
    public void A_failed_run_is_stopped_and_counts_from_its_end()
    {
        var status = CardStatusRules.Of(_quiet with { Run = Run("failed") });

        Assert.Equal((CardStatusWord.Stopped, CardStatusTone.Failed, "Stopped · Build failed", (DateTimeOffset?)_ended), (status.Word, status.Tone, status.Line, status.Since));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("succeeded", "Idle · last: Build, done")]
    public void Anything_else_is_idle_and_names_what_ran_last(string run, string line) =>
        Assert.Equal($"Idle|Quiet|{line}|False", Told(_quiet with { Run = Run(run, current: null) }));

    [Fact, Trait("Lane", "unit")]
    public void A_cancelled_run_is_stopped_and_never_idle()
    {
        Assert.Equal("Stopped|Quiet|Stopped · Build cancelled|False", Told(_quiet with { Run = Run("cancelled") }));
        Assert.Equal("Stopped|Quiet|Stopped · idea-to-shipped cancelled|False", Told(_quiet with { Run = Run("cancelled", current: null) }));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_card_nothing_ever_ran_on_is_idle_and_says_no_time()
    {
        var status = CardStatusRules.Of(_quiet);

        Assert.Equal((CardStatusWord.Idle, "Idle"), (status.Word, status.Line));
        Assert.Null(status.Since);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_card_whose_agents_background_work_runs_says_so_and_since_when_without_looking_busy()
    {
        var status = CardStatusRules.Of(_quiet with { BackgroundSince = _stepStarted });

        Assert.Equal(
            (CardStatusWord.Running, CardStatusTone.Quiet, "Running · work runs in the background", (DateTimeOffset?)_stepStarted, false),
            (status.Word, status.Tone, status.Line, status.Since, status.NeedsYou));
    }

    [Fact, Trait("Lane", "unit")]
    public void A_question_or_an_agent_at_work_goes_before_the_background_work() =>
        Assert.Equal(
            (CardStatusWord.NeedsYou, CardStatusWord.Running),
            (CardStatusRules.Of(_quiet with { Asking = true, BackgroundSince = _stepStarted }).Word, CardStatusRules.Of(_quiet with { AtWork = true, BackgroundSince = _stepStarted }).Word));

    [Fact, Trait("Lane", "unit")]
    public void An_agent_that_works_keeps_the_busy_colour() =>
        Assert.Equal(CardStatusTone.Active, CardStatusRules.Of(_quiet with { AtWork = true, BackgroundSince = _stepStarted }).Tone);

    [Fact, Trait("Lane", "unit")]
    public void A_step_that_waits_for_the_background_work_is_the_only_line_of_its_card() =>
        Assert.Equal(
            "Waiting|Quiet|Waiting for the card's agent to finish its background work.|False",
            Told(_quiet with { BackgroundSince = _stepStarted, Run = Run("running") with { SeatWait = new BoardCardSeatWait(CardWaits.Background, _stepStarted) } }));

    // a server that is left running says nothing about how the card's work ended
    [Theory, Trait("Lane", "unit")]
    [InlineData("failed", null, false, false, false, "Stopped|Failed|Stopped · Build failed|False")]
    [InlineData("succeeded", "stopped", false, false, false, "Stopped|Quiet|Stopped · No plan.|False")]
    [InlineData("succeeded", "nothing", false, false, false, "Idle|Quiet|Nothing to do · No plan.|False")]
    [InlineData("succeeded", "later", false, false, false, "Idle|Quiet|Ended · No plan.|False")]
    [InlineData("succeeded", null, true, false, false, "Done|Quiet|Done|False")]
    [InlineData("succeeded", null, true, true, false, "Merged|Quiet|Merged · not shipped yet|False")]
    [InlineData("succeeded", null, true, true, true, "Shipped|Ok|Shipped|False")]
    [InlineData("succeeded", null, false, false, false, "Running|Quiet|Running · work runs in the background|False")]
    [InlineData("cancelled", null, false, false, false, "Stopped|Quiet|Stopped · Build cancelled|False")]
    public void Background_work_takes_the_place_of_idle_only(string run, string? outcome, bool finished, bool merged, bool shipped, string told) =>
        Assert.Equal(told, Told(_quiet with
        {
            BackgroundSince = _stepStarted,
            Run = Run(run) with { Outcome = outcome is null ? null : new RunOutcome(outcome, "No plan.", "person") },
            Finished = finished,
            Merged = merged,
            Shipped = shipped,
        }));

    // why: a card that is finished, or whose agent or run works, has moved on from that start
    [Fact, Trait("Lane", "unit")]
    public void A_failed_start_is_said_where_the_card_would_else_be_idle()
    {
        var failed = _quiet with { StartFailedAt = _ended };

        var status = CardStatusRules.Of(failed);

        Assert.Equal(("Stopped|Failed|Stopped · the agent didn't start|False", _ended), (Told(failed), status.Since));
        Assert.Equal(CardStatusWord.Running, CardStatusRules.Of(failed with { AtWork = true }).Word);
        Assert.Equal(CardStatusWord.Running, CardStatusRules.Of(failed with { Run = Run("running") }).Word);
        Assert.Equal(CardStatusWord.Done, CardStatusRules.Of(failed with { Finished = true }).Word);
        Assert.Equal(CardStatusWord.Idle, CardStatusRules.Of(failed with { Run = Run("succeeded"), StartFailedAt = _changed }).Word);   // the run came after it
    }
}
