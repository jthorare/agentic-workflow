using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

// A page over the tabs: the tab under it is left unread until it shows again.
public sealed partial class ReadOnEventTests
{
    // why: a chat or a terminal over the tabs hides the board, and an agent at work writes events all the time
    [Fact]
    public void A_tab_under_a_sheet_is_not_read_until_the_sheet_closes() => UiPump.Run(async () =>
    {
        var (home, _, boards) = Home();
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        home.Tab = "Boards";
        await Start(home);
        _show!(new PhonePage("Terminal", new Covering(), static () => new object()));
        var (boardReads, rowReads) = (Count(Board), Count(Rows));
        _sindri.On(Rows, Waiting(8, question: false));
        _sindri.On(Board, Cards("New card"));
        stream.SetResult();
        await Until(() => Count(Rows) > rowReads);
        await Settle();
        Assert.Equal(boardReads, Count(Board));

        home.CloseSheet.Execute(parameter: null);
        await Until(() => boards.Cards is [{ Title: "New card" }]);
        Assert.Equal(boardReads + 1, Count(Board));
    });

    [Fact]
    public void A_sheet_that_covered_no_change_reads_nothing_when_it_closes() => UiPump.Run(async () =>
    {
        var (home, _, _) = Home();
        _ = Stream();
        _ = _sindri.Open.Add(Events);
        home.Tab = "Boards";
        await Start(home);
        _show!(new PhonePage("Terminal", new Covering(), static () => new object()));
        var reads = Count(Board);

        home.CloseSheet.Execute(parameter: null);
        await Settle();

        Assert.Equal(reads, Count(Board));
    });

    [Fact]
    public void A_board_that_fails_when_its_sheet_closes_is_read_again() => UiPump.Run(async () =>
    {
        var (home, _, boards) = Home();
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        home.Tab = "Boards";
        await Start(home);
        await Cover(stream);
        var reads = Count(Board);
        _sindri.Drop(Board);
        home.CloseSheet.Execute(parameter: null);
        await Until(() => Count(Board) > reads);
        await Settle();
        _sindri.On(Board, Cards("New card"));

        // why: the stream stays open, so only the read being made again can bring it
        for (var i = 0; i < 4 && boards.Cards is not [{ Title: "New card" }]; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(1));
            await Settle();
        }

        Assert.Equal("New card", Assert.Single(boards.Cards).Title);
    });

    [Fact]
    public void A_sheet_closed_while_the_link_is_down_leaves_the_read_to_the_link_coming_back() => UiPump.Run(async () =>
    {
        var (home, _, boards) = Home();
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        home.Tab = "Boards";
        await Start(home);
        await Cover(stream);
        var reads = Count(Board);

        home.Follow(LinkState.Reconnecting(1));
        home.CloseSheet.Execute(parameter: null);
        await Settle();
        Assert.Equal(reads, Count(Board));

        home.Follow(LinkState.Connected(5000));
        await Until(() => boards.Cards is [{ Title: "New card" }]);
        await Settle();
        Assert.Equal(reads + 1, Count(Board));
    });

    [Fact]
    public void A_change_under_a_sheet_is_not_lost_to_an_older_read_when_a_tab_takes_the_sheets_place() => UiPump.Run(async () =>
    {
        var (home, _, boards) = Home();
        var stream = Stream(8);
        _ = _sindri.Open.Add(Events);
        home.Tab = "Boards";
        await Start(home);
        var reads = Count(Board);
        var older = _sindri.Hold(Board);
        boards.Reload.Execute(parameter: null);
        await Until(() => Count(Board) > reads);
        await Cover(stream);

        _show!(home.Pages[1]);
        older.SetResult();

        await Until(() => boards.Cards is [{ Title: "New card" }]);
    });

    // A sheet comes over the tab, then a change that the tab under it leaves unread.
    private async Task Cover(TaskCompletionSource stream)
    {
        _show!(new PhonePage("Terminal", new Covering(), static () => new object()));
        var rows = Count(Rows);
        _sindri.On(Rows, Waiting(8, question: false));
        _sindri.On(Board, Cards("New card"));
        stream.SetResult();
        await Until(() => Count(Rows) > rows);
        await Settle();
    }

    private sealed class Covering : IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);

        public void Shown(bool on)
        {
            // nothing to start or stop
        }
    }
}
