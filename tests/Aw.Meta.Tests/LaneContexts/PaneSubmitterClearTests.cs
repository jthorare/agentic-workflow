using Aw.Kernel;
using Aw.Meta.Core.Coordination;
using Aw.Meta.Testing;

namespace Aw.Meta.Tests.LaneContexts;

// #5410: the box still held the line of an earlier recycle when /clear was typed after it. One Ctrl+U took the /clear row only, the error said
// "It cleared the input box; run it again", and every rerun failed the same way.
public sealed class PaneSubmitterClearTests
{
    private const string Session = "t1-api";
    private const string Leftover = "Read and continue from /d.md";

    private readonly MetaWorld _world = new();

    private async Task<Result<Unit>> SubmitClear() =>
        await new PaneSubmitter(_world.Panes, _world.Delay).Submit(Session, "/clear", CancellationToken.None, exact: true);

    private void Box(string draft)
    {
        _world.Panes.Put(Session, "claude");
        _world.Panes.Draft(Session, draft);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Every_row_of_the_box_is_cleared_before_the_error_says_so()
    {
        Box(Leftover + "\n");

        var result = await SubmitClear();

        Assert.True(result.IsError);
        Assert.Equal(string.Empty, _world.Panes.InputBox(Session));
        Assert.Contains(Leftover, result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("It cleared the input box; run it again.", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(2, _world.Panes.Clears);
        Assert.Equal(0, _world.Panes.Enters);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_run_after_a_cleared_two_row_box_submits_the_line_alone()
    {
        Box(Leftover + "\n");
        _ = await SubmitClear();

        var again = await SubmitClear();

        Assert.True(again.IsSuccess, again.IsError ? again.Error.Message : string.Empty);
        Assert.Equal([(Session, "/clear")], _world.Panes.Woken);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_box_that_stays_full_is_reported_with_what_is_left_and_no_advice_to_run_it_again()
    {
        Box(Leftover + "\n");
        _world.Panes.IgnoreClear = true;

        var result = await SubmitClear();

        Assert.True(result.IsError);
        Assert.Contains("It could not clear the input box", result.Error.Message, StringComparison.Ordinal);
        Assert.Contains("still shows '" + Leftover, result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("run it again", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("still in the input box", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(0, _world.Panes.Enters);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_box_that_can_not_be_read_back_is_not_called_cleared()
    {
        Box(Leftover + "\n");
        _world.Panes.ShowAfterClear(Session, "no box on this screen\n");

        var result = await SubmitClear();

        Assert.True(result.IsError);
        Assert.DoesNotContain("It cleared the input box", result.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("run it again", result.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_placeholder_of_an_empty_box_counts_as_cleared()
    {
        Box(Leftover);
        _world.Panes.ShowAfterClear(Session, "────\n❯ Try \"fix the failing test\"\n────\n");

        var result = await SubmitClear();

        Assert.True(result.IsError);
        Assert.Contains("It cleared the input box; run it again.", result.Error.Message, StringComparison.Ordinal);
        Assert.Equal(1, _world.Panes.Clears);
    }
}
