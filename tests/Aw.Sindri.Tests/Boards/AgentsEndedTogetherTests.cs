using Aw.Kernel.Testing;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Features.Boards;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Boards;

/// <summary>Which ends count as many agents that ended at once (issue 7063).</summary>
[Lane(TestLane.Unit)]
public sealed class AgentsEndedTogetherTests
{
    private static readonly DateTimeOffset _at = KnownInstants.Epoch;
    private int _count;

    private LaunchRow Row(SessionEndReason reason, double seconds, bool closed = false) =>
        new(LaunchId.From("LCH-" + (++_count).ToString("x32", System.Globalization.CultureInfo.InvariantCulture)), ItemId.From("ITM-" + new string('3', 32)), Repo: null, LaunchMode.Open, AgentId.From("claude-code"), "click",
            LaunchState.Started, _at, _at, Code: null, Message: null, Stage: null, SessionId.From("conversation"), ReportedSessionId: null, TabTitle: null, Viewer: null, Late: false, Attach: null,
            CatalogSource: null, ArgvHash: null, new LaunchEnd(reason, 0, _at.AddSeconds(seconds)) { TerminalClosed = closed }, new LaunchStep(), Sequence: 1);

    private static IReadOnlyList<AgentsEndedTogether> Of(params LaunchRow[] rows) => AgentsEndedTogether.Of(rows, _at.AddHours(1));

    [Fact]
    public void Closed_terminals_a_few_seconds_apart_are_one_group()
    {
        var group = Assert.Single(Of(Row(SessionEndReason.Exit, 4, closed: true), Row(SessionEndReason.Exit, 0, closed: true), Row(SessionEndReason.Exit, 12, closed: true)));

        Assert.Equal((_at, true, 3), (group.At, group.Closed, group.Launches.Count));
    }

    [Fact]
    public void Agents_lost_with_the_computer_are_a_group_that_names_no_closed_terminal()
    {
        var group = Assert.Single(Of(Row(SessionEndReason.Lost, 0), Row(SessionEndReason.Lost, 1)));

        Assert.False(group.Closed);
    }

    [Fact]
    public void One_closed_terminal_is_no_group() => Assert.Empty(Of(Row(SessionEndReason.Exit, 0, closed: true), Row(SessionEndReason.Exit, 60, closed: true)));

    [Theory]
    [InlineData(SessionEndReason.Exit)]
    [InlineData(SessionEndReason.Idle)]
    [InlineData(SessionEndReason.Limit)]
    [InlineData(SessionEndReason.Interrupted)]
    public void Agents_that_were_done_or_stopped_are_no_group(SessionEndReason reason) => Assert.Empty(Of(Row(reason, 0), Row(reason, 1), Row(reason, 2)));

    [Fact]
    public void The_newest_group_comes_first_and_one_older_than_a_day_is_left_out()
    {
        LaunchRow[] rows = [Row(SessionEndReason.Lost, 0), Row(SessionEndReason.Lost, 1), Row(SessionEndReason.Lost, 600), Row(SessionEndReason.Lost, 601)];

        Assert.Equal([_at.AddSeconds(600), _at], AgentsEndedTogether.Of(rows, _at.AddHours(1)).Select(static g => g.At));
        Assert.Empty(AgentsEndedTogether.Of(rows, _at.AddHours(25)));
    }
}
