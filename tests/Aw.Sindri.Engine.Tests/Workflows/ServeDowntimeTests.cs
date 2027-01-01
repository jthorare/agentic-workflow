using Aw.Kernel.Testing;
using Aw.Sindri.Infrastructure.Workflows.Activities;

namespace Aw.Sindri.Tests.Workflows;

/// <summary>How long Sindri was stopped inside a span, from the ledger's stops and starts (issue 6025).</summary>
[Lane(TestLane.Unit)]
public sealed class ServeDowntimeTests
{
    private static readonly DateTimeOffset _t = new(2026, 12, 25, 8, 0, 0, TimeSpan.Zero);

    private static DateTimeOffset At(int minute) => _t.AddMinutes(minute);

    [Fact]
    public void A_stop_and_the_start_after_it_count_as_stopped_time()
    {
        var down = ServeDowntime.Sum([(At(10), false), (At(12), true)], At(0), At(30));

        Assert.Equal(TimeSpan.FromMinutes(2), down);
    }

    [Fact]
    public void Only_the_part_inside_the_span_counts()
    {
        var down = ServeDowntime.Sum([(At(-5), false), (At(3), true), (At(28), false), (At(40), true)], At(0), At(30));

        Assert.Equal(TimeSpan.FromMinutes(5), down);
    }

    [Fact]
    public void A_start_with_no_stop_before_it_counts_nothing()
    {
        var down = ServeDowntime.Sum([(At(2), true), (At(10), true), (At(20), false)], At(0), At(30));

        Assert.Equal(TimeSpan.Zero, down);
    }

    [Fact]
    public async Task Marks_reads_back_to_the_first_start_before_the_span()
    {
        var events = new Dictionary<string, DateTimeOffset>(StringComparer.Ordinal)
        {
            ["process.started:1"] = At(-60),
            ["process.stopped:1"] = At(-50),
            ["process.started:2"] = At(-10),
            ["process.stopped:2"] = At(10),
            ["process.started:4"] = At(12),   // epoch 3 took the lease and never started
        };
        var asked = new List<string>();

        var marks = await ServeDowntime.Marks(4, key =>
        {
            asked.Add(key);
            return ValueTask.FromResult(events.TryGetValue(key, out var at) ? at : (DateTimeOffset?)null);
        }, At(0));

        (DateTimeOffset At, bool Up)[] expected = [(At(12), true), (At(10), false), (At(-10), true)];
        Assert.Equal(expected, marks);
        Assert.DoesNotContain("process.started:1", asked, StringComparer.Ordinal);
        Assert.Equal(TimeSpan.FromMinutes(2), ServeDowntime.Sum(marks, At(0), At(30)));
    }
}
