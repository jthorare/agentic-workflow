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
    private readonly List<int> _done = [];
    private readonly List<string> _remembered = [];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private EndedTogetherViewModel Line() => new(static () => new Uri("http://127.0.0.1:7410"), _api, _clock, _done.Add) { Dismissed = _remembered.Add };

    private static EndedAgentsView View(int ended, params string[] cards) => new(ended, _at, TerminalsClosed: true, cards);

    [Fact]
    public async Task It_says_what_happened_and_one_press_brings_the_ones_at_work_back()
    {
        _api.EndedTogether = View(3, "a", "b");
        var line = Line();
        await line.Follow(Token);

        Assert.True(line.HasAgents);
        Assert.Equal(("3 agents ended at 04:57, because their terminals were closed. 2 of them were at work.", "Bring 2 back"), (line.Text, line.Button));

        await line.BringBack(Token);

        Assert.Equal(_at, Assert.Single(_api.BroughtBack).At);
        Assert.False(line.HasAgents);
        Assert.Equal(2, Assert.Single(_done));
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
        Assert.Empty(_done);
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

    [Theory]
    [InlineData(2, 2, true, "2 agents ended at 04:57, because their terminals were closed.")]
    [InlineData(2, 1, false, "2 agents ended at 04:57, because their terminals were gone. 1 of them was at work.")]
    public void The_line_names_the_reason_and_who_was_at_work(int ended, int atWork, bool closed, string text) => Assert.Equal(text, Labels.EndedTogether(ended, atWork, _at, _at, closed));

    [Fact]
    public void An_end_of_yesterday_names_its_day() => Assert.StartsWith("2 agents ended at Jan 1, 04:57,", Labels.EndedTogether(2, 2, _at, _at.AddHours(20), closed: true), StringComparison.Ordinal);
}
