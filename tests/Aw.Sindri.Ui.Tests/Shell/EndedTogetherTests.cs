using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Shell;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Shell;

/// <summary>The one line about agents that ended together, and its button (issue 7063).</summary>
[Lane(TestLane.Unit)]
public sealed class EndedTogetherTests
{
    private static readonly DateTimeOffset _at = KnownInstants.Epoch.AddHours(4).AddMinutes(57);
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch.AddHours(5));
    private readonly FakeSindriApi _api = new();
    private readonly List<string> _said = [];
    private readonly List<string> _remembered = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private EndedTogetherViewModel Line() => new(static () => new Uri("http://127.0.0.1:7410"), _api, _clock, _said.Add) { Dismissed = _remembered.Add };

    private static EndedAgentsView View(int ended, params string[] cards) => new(ended, _at, TerminalsClosed: true, cards);

    [Fact]
    public async Task It_says_who_can_come_back_and_why_the_others_stay_and_after_the_press_how_far_it_is()
    {
        _api.EndedTogether = View(4, "a", "b") with { Staying = ["1 was on a finished card", "1 comes back only with Resume on its card"] };
        var line = Line();
        await line.Follow(Token);

        const string Others = " The others: 1 was on a finished card, 1 comes back only with Resume on its card.";
        Assert.Equal("4 agents ended at 04:57, because their terminals were closed. 2 can come back." + Others, line.Text);
        Assert.Equal((true, true, "Bring 2 back", "Not now"), (line.HasAgents, line.CanBringBack, line.Button, line.DismissText));

        await line.BringBack(Token);

        Assert.Equal(_at, Assert.Single(_api.BroughtBack).At);
        Assert.Equal("4 agents ended at 04:57, because their terminals were closed. 0 of 2 are back. 2 still to come, a few at a time." + Others, line.Text);
        Assert.Equal((true, false, "Hide"), (line.HasAgents, line.CanBringBack, line.DismissText));
        Assert.Empty(_said);
    }

    [Fact]
    public async Task It_reads_on_until_all_are_back_and_names_the_card_of_one_that_is_not()
    {
        _api.EndedTogether = View(2, "a", "b");
        var line = Line();
        await line.Follow(Token);
        await line.BringBack(Token);

        _api.EndedTogether = View(2) with { Back = 1, Coming = 1 };
        await Settled();
        Assert.EndsWith("1 of 2 are back. 1 still to come, a few at a time.", line.Text, StringComparison.Ordinal);

        _api.EndedTogether = View(2) with { Back = 1, Failed = ["\u201cPack the boxes\u201d did not come back. The agent ended three times before it took the message."] };
        await Settled();
        Assert.EndsWith("1 of 2 are back. \u201cPack the boxes\u201d did not come back. The agent ended three times before it took the message.", line.Text, StringComparison.Ordinal);
        Assert.True(line.HasAgents);
    }

    [Fact]
    public async Task A_press_that_finds_nobody_says_so_in_plain_words()
    {
        _api.EndedTogether = View(2, "a", "b");
        var line = Line();
        await line.Follow(Token);
        _api.EndedTogether = new EndedAgentsView();   // another app pressed, and all are back

        await line.BringBack(Token);

        Assert.Equal("Nothing was started. These agents were asked before, or their cards changed.", Assert.Single(_said));
        Assert.False(line.HasAgents);
    }

    [Fact]
    public async Task A_refused_press_says_why_and_keeps_the_line()
    {
        _api.EndedTogether = View(2, "a", "b");
        _api.BringBackProblem = new Error("SND-AUTH-002", ErrorKind.Forbidden, "Not you");
        var line = Line();
        await line.Follow(Token);

        await line.BringBack(Token);

        Assert.Equal((true, "Not you", false), (line.HasAgents, line.Problem, line.IsSending));
        Assert.Empty(_said);
    }

    [Fact]
    public async Task Not_now_takes_the_line_away_for_these_agents_and_the_next_ones_show_again()
    {
        _api.EndedTogether = View(2, "a", "b");
        var line = Line();
        await line.Follow(Token);
        line.Dismiss();
        Assert.False(line.HasAgents);

        var next = Line();   // the app was opened again
        next.Restore(Assert.Single(_remembered));
        await next.Follow(Token);
        Assert.False(next.HasAgents);

        _api.EndedTogether = View(2, "a", "b") with { At = _at.AddMinutes(2) };
        await next.Follow(Token);
        Assert.True(next.HasAgents);
    }

    [Fact]
    public async Task A_line_that_was_hidden_comes_back_for_an_agent_that_then_did_not_come_back_until_that_is_hidden_too()
    {
        _api.EndedTogether = View(2) with { Coming = 1, Back = 1 };
        var line = Line();
        await line.Follow(Token);
        line.Dismiss();
        Assert.False(line.HasAgents);

        _api.EndedTogether = View(2) with { Back = 1, Failed = ["\u201cPack the boxes\u201d did not come back. Its start failed."] };
        await Settled();
        Assert.True(line.HasAgents);

        line.Dismiss();
        Assert.False(line.HasAgents);
        Assert.Equal(2, _remembered.Count);
    }

    [Fact]
    public async Task It_reads_once_more_when_Sindri_had_time_to_see_that_the_agents_are_gone()
    {
        var line = Line();
        await line.Follow(Token);
        Assert.False(line.HasAgents);

        _api.EndedTogether = View(2, "a", "b");
        _clock.Advance(EndedTogetherViewModel.Settle);
        await Task.Yield();

        Assert.True(line.HasAgents);
    }

    [Fact]
    public void Lost_terminals_have_their_own_reason() =>
        Assert.Equal("2 agents ended at 04:57, because their terminals were gone.", Labels.EndedTogether(View(2, "a", "b") with { TerminalsClosed = false }, _at, _at));

    [Fact]
    public void An_end_of_yesterday_names_its_day() => Assert.StartsWith("2 agents ended at Jan 1, 04:57,", Labels.EndedTogether(View(2, "a", "b"), _at, _at.AddHours(20)), StringComparison.Ordinal);

    private async Task Settled()
    {
        _clock.Advance(EndedTogetherViewModel.Settle);
        await Task.Yield();
    }
}
