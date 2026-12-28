using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Doctor;
using Aw.Sindri.Features.RunDoctor;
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

    [Theory]
    [InlineData(1, "still going: check1 12 s\n")]
    [InlineData(3, "still going: check1 12 s, check2 12 s, check3 12 s\n")]
    [InlineData(5, "still going: check1 12 s, check2 12 s, check3 12 s, and 2 more\n")]
    public void The_line_about_a_wait_names_the_first_three_checks_and_counts_the_rest(int count, string line) =>
        Assert.Equal(line, DoctorText.StillGoing([.. Enumerable.Range(1, count).Select(i => new RunningCheck(string.Create(CultureInfo.InvariantCulture, $"check{i}"), TimeSpan.FromSeconds(12.4)))]));
}
