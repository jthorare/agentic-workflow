using Avalonia.Controls;
using Avalonia.Threading;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>While a take back or a release runs, the buttons that start one are off.</content>
public sealed partial class CardPageTests
{
    [Fact]
    public Task Take_back_and_Release_are_off_while_one_of_them_runs() => OnUi(async () =>
    {
        _sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"uncertain","pendingReplyId":"p1","waiting":[{"replyId":"a","note":"n","text":"one","from":"owner"},{"replyId":"b","note":"n","text":"two","from":"owner"}]}}""");
        var window = await Show(Closed);
        Tap(Rows(window)[0]);
        await _tab.Reading;
        Dispatcher.UIThread.RunJobs();
        var talk = Assert.IsType<PhoneBoardCard>(Assert.Single(Shown<CardView>(window)).DataContext).Talk!;
        Assert.Equal([true, true, true], Starts(window), EqualityComparer<bool>.Default);
        var held = _sindri.Hold("POST /sindri/agents/wake/cancel");

        var tap = talk.Waiting[0].TakeBack.Run();
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([false, false, false], Starts(window), EqualityComparer<bool>.Default);

        held.SetResult();
        await tap;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal([true, true, true], Starts(window), EqualityComparer<bool>.Default);
        window.Close();
    });

    // Whether each "Take back" and "Release" takes a tap.
    private static List<bool> Starts(Window window) => [.. Shown<Button>(window).Where(static b => b.Content is "Take back" or "Release").Select(static b => b.IsEffectivelyEnabled)];
}
