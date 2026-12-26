using Aw.Sindri.Core.Boards;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A column sends its skill to the card's agent as one typed line (issue 6782).</summary>
public sealed partial class CardReplyServiceTests
{
    private const string Entry = "column:Doing:1:1:1";
    private const string Line42 = "/prChampion 42";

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

    private static ColumnSkill Champion(string key) => new(_card, "prChampion", ColumnSkillInput.Pull, key);

    private async Task<(World World, Never Card, IColumnSkills Columns)> Columns(string title = "Add a button")
    {
        var w = await World.Start(_home.Path);
        var card = await Never.Start(w, title: title, pr: "acme/app#42");
        return (w, card, card.Columns());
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
        public bool Installed(string skill, IReadOnlyList<string> projects, bool sandboxed) => string.Equals(skill, "prChampion", StringComparison.Ordinal);
    }
}
