using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Host.Commands;

namespace Aw.Sindri.Tests.Commands;

/// <summary>Each 'sindri doctor' line ends with how long its check took (issue 6585).</summary>
[Lane(TestLane.Unit)]
public sealed class DoctorTextTests
{
    [Theory]
    [InlineData(0L, "[0 ms]")]
    [InlineData(999L, "[999 ms]")]
    [InlineData(1_000L, "[1.0 s]")]
    [InlineData(75_940L, "[75.9 s]")]
    public void The_line_ends_with_the_time_of_its_check(long elapsedMs, string time)
    {
        var line = DoctorText.Line(new DoctorCheck("context:map", CheckState.Warn, "slow", "wait") { ElapsedMs = elapsedMs });

        Assert.Equal($"warn  context:map       slow (fix: wait) {time}\n", line);
    }

    [Fact]
    public void A_row_that_nobody_timed_shows_no_time() =>
        Assert.Equal("ok    lease             free\n", DoctorText.Line(new DoctorCheck("lease", CheckState.Ok, "free", Fix: null)));
}
