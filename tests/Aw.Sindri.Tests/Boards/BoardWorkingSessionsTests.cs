using Aw.Kernel.Testing;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.Boards;

namespace Aw.Sindri.Tests.Boards;

/// <summary>A linked session counts as working only while the collector sees it running (issue 5810).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardWorkingSessionsTests
{
    private static readonly DateTimeOffset _now = new(2026, 12, 22, 20, 0, 0, TimeSpan.Zero);

    [Theory]
    [InlineData(SessionState.Running, 0, 1)]
    [InlineData(SessionState.Idle, 0, 0)]
    [InlineData(SessionState.Asking, 0, 0)]
    [InlineData(SessionState.Unknown, 0, 0)]
    [InlineData(SessionState.Running, 61, 0)]     // the collector's last pass is old
    public void Only_a_running_session_of_a_fresh_pass_counts(SessionState state, int age, int working)
    {
        var session = new ObservedSession(new SessionRef(AgentId.From("claude-code"), SessionId.From("s1")), 1, 1, state, default, _now);
        var snapshot = new SessionSnapshot([session], [], [], _now.AddSeconds(-age));

        Assert.Equal(working, BoardWorkingSessions.Count(["s1", "gone"], BoardWorkingSessions.Running(snapshot, _now)));
    }

    [Fact]
    public void No_pass_at_all_counts_nothing() => Assert.Empty(BoardWorkingSessions.Running(snapshot: null, _now));
}
