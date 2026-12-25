using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Linear;

namespace Aw.Sindri.Ui.Tests.Linear;

/// <summary>A typed or sent reply against what happens around it (#5480): writes turn off, its thread goes, or the owner presses Discard while it is out.</summary>
[Lane(TestLane.Unit)]
public sealed class LinearReplyBoxTests
{
    private const string Reply = "Then we agree.";

    private readonly ThreadedCommentFixture _f = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task A_typed_reply_stays_on_screen_when_writes_turn_off()
    {
        var thread = await _f.Typed(Reply, Token);

        _f.Edit.Sheet.Threads.CanReply = false;

        Assert.Equal((true, false, Reply), (thread.ShowsReplyBox, thread.CanType, thread.ReplyText));
    }

    [Fact]
    public async Task A_typed_reply_whose_thread_Linear_no_longer_serves_stays()
    {
        var thread = await _f.Typed(Reply, Token);
        _f.Issue["comments"]!.AsArray().Clear();
        _f.Serve();

        await _f.Edit.Sheet.Open(LinearIssueEditFixture.Url, "ENG-12", Token);

        Assert.Same(thread, Assert.Single(_f.Edit.Sheet.Threads.Threads));
        Assert.Equal(Reply, thread.ReplyText);
    }

    [Fact]
    public async Task Discard_is_off_and_does_nothing_while_a_reply_is_out()
    {
        var thread = await _f.Typed(Reply, Token);
        var sheet = _f.Edit.Sheet;
        var gate = _f.Edit.Server.LinearCommentGate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var posting = thread.Post(Token);
        _ = sheet.Leaving();

        sheet.Discard();
        var held = (sheet.CanDiscard, sheet.IsConfirmingDiscard, thread.ReplyText);
        gate.SetResult();
        await posting;

        Assert.Equal((false, true, Reply), held);
        Assert.True(sheet.CanDiscard);
    }
}
