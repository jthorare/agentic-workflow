using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <content>While the computer has not answered a take back or a release, the card says so and starts no second one.</content>
public sealed partial class CardReplyTakeBackTests
{
    private const string Release = Reply + "/release";
    private const string TakingBack = "Taking it back\u2026";
    private const string Releasing = "Releasing\u2026";

    [Fact]
    public async Task Take_back_says_so_until_the_answer_and_a_second_tap_starts_no_second_request()
    {
        await TwoWaiting();
        Answers("cancelled");
        var held = _sindri.Hold(Cancel);

        var first = _talk.Waiting[0].TakeBack.Run();
        Assert.Equal(TakingBack, _talk.Doing);

        await _talk.Waiting[1].TakeBack.Run();
        await _talk.Read();

        Assert.Equal(TakingBack, _talk.Doing);
        _ = Assert.Single(_sindri.Calls, static c => c == Cancel);

        held.SetResult();
        await first;

        Assert.Null(_talk.Doing);
    }

    [Fact]
    public async Task The_take_back_line_goes_when_the_link_is_lost()
    {
        await TwoWaiting();
        var held = _sindri.Hold(Cancel);
        _sindri.Drop(Detail);   // why: a read that still lists the row would say that it still waits
        var tap = _talk.Waiting[0].TakeBack.Run();

        // the route has no answer: the connection drops
        held.SetResult();
        await tap;

        Assert.Equal((null, CardLabels.TakeBackNoAnswer), (_talk.Doing, _talk.Note));
    }

    [Fact]
    public async Task The_take_back_line_goes_when_Sindri_refuses()
    {
        await TwoWaiting();
        Refuses("SND-WAKE-013");
        var held = _sindri.Hold(Cancel);
        var tap = _talk.Waiting[0].TakeBack.Run();

        held.SetResult();
        await tap;

        Assert.Null(_talk.Doing);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Release_says_so_until_the_answer(bool answered)
    {
        Says("""{"availability":"uncertain","pendingReplyId":"p1","reason":"x"}""");
        await _talk.Read();
        if (answered)
        {
            _sindri.On(Release, "{}");
        }

        var held = _sindri.Hold(Release);
        await _talk.AskRelease.Run();
        var tap = _talk.Release.Run();

        Assert.Equal(Releasing, _talk.Doing);

        held.SetResult();
        await tap;

        Assert.Null(_talk.Doing);
    }

    private async Task TwoWaiting()
    {
        Says("""{"availability":"unavailable","waiting":[{"replyId":"a","note":"n","text":"one","from":"owner"},{"replyId":"b","note":"n","text":"two","from":"owner"}]}""");
        await _talk.Read();
    }
}
