using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Words;

[Trait("Lane", "unit")]
public sealed class LockGateTests
{
    private static readonly TimeSpan _five = TimeSpan.FromMinutes(5);
    private static readonly DateTimeOffset _now = KnownInstants.Epoch;

    [Theory]
    [InlineData(0, 5, false)]
    [InlineData(299, 5, false)]
    [InlineData(300, 5, true)]
    [InlineData(86400, 5, true)]
    [InlineData(0, 0, true)]
    [InlineData(-1, 5, true)]
    public void The_app_locks_after_the_chosen_time_away_or_when_the_clock_went_back(int awaySeconds, int afterMinutes, bool locks)
    {
        var gate = new LockGate();
        gate.Leave(_now);
        Assert.Equal(locks, gate.Return(_now.AddSeconds(awaySeconds), on: true, TimeSpan.FromMinutes(afterMinutes)));
        Assert.Equal(locks, gate.IsLocked);
        Assert.False(gate.IsAway);
    }

    [Fact]
    public void With_the_lock_off_it_never_locks()
    {
        var gate = new LockGate();
        gate.Leave(_now);
        Assert.False(gate.Return(_now.AddDays(3), on: false, _five));
    }

    [Fact]
    public void Leaving_twice_counts_from_the_first_time()
    {
        var gate = new LockGate();
        gate.Leave(_now);
        gate.Leave(_now.AddMinutes(4));
        Assert.True(gate.Return(_now.AddMinutes(6), on: true, _five));
    }

    [Fact]
    public void A_yes_to_a_question_from_before_the_app_left_unlocks_nothing()
    {
        var gate = new LockGate();
        gate.Lock();
        var asked = gate.Turn;
        gate.Leave(_now);
        _ = gate.Return(_now.AddSeconds(1), on: true, _five);
        Assert.False(gate.Answer(passed: true, asked));
        Assert.True(gate.IsLocked);
        Assert.True(gate.Answer(passed: true, gate.Turn));
        Assert.False(gate.IsLocked);
    }

    [Fact]
    public void A_no_leaves_it_locked()
    {
        var gate = new LockGate();
        gate.Lock();
        Assert.False(gate.Answer(passed: false, gate.Turn));
        Assert.True(gate.IsLocked);
    }
}
