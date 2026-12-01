using Aw.Meta.Core.HookCosts;

namespace Aw.Meta.Tests.HookCosts;

// Reading a session file: every usable line is a record; a line that can't be used is left out and counted, never guessed at.
public sealed class HookCostLinesTests
{
    private const string Good = """{"v":1,"ts":1795510634,"hook":"done-gate","hv":"eeafd73e","provider":"claude","event":"Stop","sid":"s-1","rc":0,"us":55087,"out":3,"err":7,"call":"s-1:1:1795510634.0"}""";

    [Fact, Trait("Lane", "unit")]
    public void The_fixture_session_reads_as_its_records_in_file_order()
    {
        var batch = HookCostLines.Parse(HookCostFixture.Claude);

        Assert.Equal(6, batch.Records.Count);
        Assert.Equal(0, batch.Skips.Total);
        Assert.Equal(new HookCostRecord("claude", "done-gate", 1795510634, 0, 55087, 0, 0), batch.Records[0]);
        Assert.Equal(2, batch.Records[3].Rc);
        Assert.Equal(139, batch.Records[3].Err);
    }

    [Fact, Trait("Lane", "unit")]
    public void An_unknown_time_stays_unknown_and_is_never_zero()
    {
        var record = HookCostLines.Parse(HookCostFixture.Claude).Records[5];

        Assert.Equal("trait-check-stop", record.Hook);
        Assert.Null(record.Us);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_last_line_cut_short_is_skipped_and_counted()
    {
        var batch = HookCostLines.Parse(HookCostFixture.Codex);

        Assert.Equal(5, batch.Records.Count);
        Assert.Equal(new HookCostSkips(CutOff: 1, Oversize: 0, Invalid: 0), batch.Skips);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_line_over_4_KiB_is_skipped_and_counted()
    {
        var huge = Good.Replace("\"s-1:1:1795510634.0\"", "\"" + new string('x', HookCostLines.MaxLineBytes) + "\"", StringComparison.Ordinal);

        var batch = HookCostLines.Parse(Good + "\n" + huge + "\n" + Good + "\n");

        Assert.Equal(2, batch.Records.Count);
        Assert.Equal(new HookCostSkips(CutOff: 0, Oversize: 1, Invalid: 0), batch.Skips);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("not json")]
    [InlineData("[1,2]")]
    [InlineData("""{"v":2,"hook":"done-gate","provider":"claude"}""")]
    [InlineData("""{"v":1,"provider":"claude"}""")]
    [InlineData("""{"v":1,"hook":"../escape","provider":"claude"}""")]
    public void A_line_that_is_no_version_1_record_is_skipped_and_counted(string line)
    {
        var batch = HookCostLines.Parse(Good + "\n" + line + "\n\n" + Good + "\n");

        Assert.Equal(2, batch.Records.Count);
        Assert.Equal(new HookCostSkips(CutOff: 0, Oversize: 0, Invalid: 1), batch.Skips);
    }

    // 253402300799 is the last second of the year 9999, the last one a date can hold: a larger ts comes from a broken writer.
    [Theory, Trait("Lane", "unit")]
    [InlineData(253402300800)]
    [InlineData(long.MaxValue)]
    [InlineData(-1)]
    public void A_record_whose_ts_is_no_date_is_skipped_and_counted(long ts)
    {
        var batch = HookCostLines.Parse(HookCostLine.Of("done-gate", us: 1_000) + HookCostLine.Of("done-gate", us: 2_000, ts: ts));

        Assert.Equal(1_000, Assert.Single(batch.Records).Us);
        Assert.Equal(new HookCostSkips(CutOff: 0, Oversize: 0, Invalid: 1), batch.Skips);
    }

    // Item 15 of issue 4630: a ts that is a number and no whole one in a long's range was a record with no time. The record
    // contract says "integer or null", so anything else is a broken line.
    [Theory, Trait("Lane", "unit")]
    [InlineData("99999999999999999999")]
    [InlineData("-99999999999999999999")]
    [InlineData("2.5e11")]
    [InlineData("1795510634.5")]
    [InlineData("\"1795510634\"")]
    [InlineData("true")]
    public void A_record_whose_ts_is_no_whole_number_in_range_is_skipped_and_counted(string ts)
    {
        var broken = HookCostLine.Of("done-gate", us: 2_000, ts: 424242).Replace("\"ts\":424242", "\"ts\":" + ts, StringComparison.Ordinal);

        var batch = HookCostLines.Parse(HookCostLine.Of("done-gate", us: 1_000) + broken);

        Assert.Contains("\"ts\":" + ts, broken, StringComparison.Ordinal);
        Assert.Equal(1_000, Assert.Single(batch.Records).Us);
        Assert.Equal(new HookCostSkips(CutOff: 0, Oversize: 0, Invalid: 1), batch.Skips);
    }

    [Fact, Trait("Lane", "unit")]
    public void A_ts_of_0_is_a_record_dated_1970()
    {
        var batch = HookCostLines.Parse(HookCostLine.Of("done-gate", us: 1_000, ts: 0));

        Assert.Equal(0, Assert.Single(batch.Records).Ts);
        Assert.Equal(HookCostSkips.None, batch.Skips);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("\"ts\":null,")]
    [InlineData("")]
    public void A_ts_that_is_null_or_absent_is_a_record_with_no_time(string ts)
    {
        var line = HookCostLine.Of("done-gate", us: 1_000, ts: 424242).Replace("\"ts\":424242,", ts, StringComparison.Ordinal);

        var batch = HookCostLines.Parse(line);

        Assert.DoesNotContain("424242", line, StringComparison.Ordinal);
        Assert.Null(Assert.Single(batch.Records).Ts);
        Assert.Equal(HookCostSkips.None, batch.Skips);
    }

    // Bash writes "wd" only as 1. A reader takes null as absent and 0 as no kill (item 4 of the leftovers of issue 4630); any other
    // value was read as an ordinary timed call, inside the p95. It is a broken line.
    [Theory, Trait("Lane", "unit")]
    [InlineData("2")]
    [InlineData("-1")]
    [InlineData("1.5")]
    [InlineData("true")]
    [InlineData("\"1\"")]
    public void A_record_whose_wd_is_not_0_or_1_is_skipped_and_counted(string wd)
    {
        var broken = HookCostLine.Of("done-gate", us: 10_002_000, wd: true).Replace("\"wd\":1", "\"wd\":" + wd, StringComparison.Ordinal);

        var batch = HookCostLines.Parse(HookCostLine.Of("done-gate", us: 1_000) + broken + HookCostLine.Of("done-gate", us: 10_002_000, wd: true));

        Assert.Contains("\"wd\":" + wd, broken, StringComparison.Ordinal);
        Assert.Equal([false, true], batch.Records.Select(static r => r.WatchdogKill));
        Assert.Equal(new HookCostSkips(CutOff: 0, Oversize: 0, Invalid: 1), batch.Skips);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("null", false)]
    [InlineData("0", false)]
    [InlineData("1", true)]
    public void A_record_whose_wd_is_null_0_or_1_is_a_record_and_only_1_is_a_kill(string wd, bool kill)
    {
        var line = HookCostLine.Of("done-gate", us: 10_002_000, wd: true).Replace("\"wd\":1", "\"wd\":" + wd, StringComparison.Ordinal);

        var batch = HookCostLines.Parse(line);

        Assert.Equal(kill, Assert.Single(batch.Records).WatchdogKill);
        Assert.Equal(HookCostSkips.None, batch.Skips);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_last_second_a_date_can_hold_is_still_a_record()
    {
        var batch = HookCostLines.Parse(HookCostLine.Of("done-gate", us: 1_000, ts: 253402300799));

        Assert.Equal(253402300799, Assert.Single(batch.Records).Ts);
    }
}
