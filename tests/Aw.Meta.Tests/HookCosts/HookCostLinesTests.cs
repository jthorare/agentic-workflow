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
}
