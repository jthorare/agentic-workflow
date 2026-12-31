using Aw.Kernel.Testing;

namespace Aw.Analyzers.Tests;

[Lane(TestLane.Unit)]
public sealed class RemoveAfterAnalyzerTests
{
    [Theory]
    [InlineData("// @removeAfter 2000-02-29: old bridge")]
    [InlineData("/* @removeAfter 2099-12-31: keep until migration */")]
    [InlineData("// Sends the remove after the question was asked.")]
    [InlineData("/// <summary>Sends the remove after the question was asked. The page sends one remove per worktree at a time, so a second call while one is in flight sends nothing.</summary>")]
    [InlineData("/// <summary>Sends the remove after the question was asked. @removeAfter</summary>")]
    [InlineData("/** <summary>TEMP remove after rollout</summary> */")]
    [InlineData("class Probe { const string Text = \"// @removeAfter\"; }")]
    [InlineData("// template: remove after generation")]
    public async Task Ignores_expiry_and_non_actionable_text(string source) =>
        Assert.Empty(await AnalyzerHarness.Run(new RemoveAfterAnalyzer(), "Aw.Probe", source));

    [Theory]
    [InlineData("// AW1010 is reserved for Lane 1's @removeAfter analyzer.")]
    [InlineData("// @removeAfter")]
    [InlineData("// @removeAfter 2027-02-30: impossible")]
    [InlineData("// @removeAfter 1900-02-29: impossible")]
    [InlineData("// @removeAfter 2027-2-01: short")]
    [InlineData("// @removeAfter 2027-02-01 missing colon")]
    [InlineData("// @removeAfter 2027-02-01: \t")]
    [InlineData("/* @removeAfter 2027-02-01: */")]
    [InlineData("// TODO: remove after cutover")]
    [InlineData("// fixme - REMOVE AFTER upgrade")]
    [InlineData("// HACK: shim to remove after release")]
    [InlineData("/* TEMP remove after rollout */")]
    public async Task Requires_a_calendar_date_and_reason(string source) =>
        Assert.Equal(["AW1010@1"], await AnalyzerHarness.Run(new RemoveAfterAnalyzer(), "Aw.Probe", source));

    [Fact]
    public async Task Reports_the_marker_line_inside_a_block_without_borrowing_a_reason()
    {
        var found = await AnalyzerHarness.Run(new RemoveAfterAnalyzer(), "Aw.Probe",
            "/* bridge\n * @removeAfter 2027-02-01:\n * next line\n * @removeAfter bad\n */");
        Assert.Equal(["AW1010@2", "AW1010@4"], found);
    }
}
