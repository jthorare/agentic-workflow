using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Workshop;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Tests.Workshop;

/// <summary>Two sign-ins of one app side by side (parity row 124): a second page of its own, which goes where the first goes and ends with it.</summary>
[Lane(TestLane.Unit)]
public sealed class WorkshopTwoSignInsTests
{
    private const string Home = "http://localhost:5173/";

    private readonly FakeWebEngine _engine = new();
    private readonly WorkshopPageViewModel _page;

    public WorkshopTwoSignInsTests()
    {
        _page = new WorkshopPageViewModel(_engine, new FakeTimeProvider(A.Noon));
        _page.SetShown(shown: true);
    }

    private FakeWebPage First => _engine.Pages[0];

    private void Open()
    {
        _page.AddressText = "localhost:5173";
        _page.Open();
        First.Load(Home);
    }

    private void Two()
    {
        Open();
        _page.ToggleSecond();
    }

    [Fact]
    public void There_is_nothing_to_split_before_a_page_shows()
    {
        Assert.False(_page.CanSplit);

        _page.ToggleSecond();

        Assert.Empty(_engine.Pages);
        Assert.False(_page.IsTwo);
    }

    [Fact]
    public void The_second_sign_in_is_a_page_of_its_own_at_the_same_address()
    {
        Two();

        Assert.Equal(2, _engine.Pages.Count);
        Assert.Same(_engine.Last, _page.Second);
        Assert.Equal(["go " + Home], _engine.Last.Calls);
        Assert.True(_page.IsTwo);
    }

    [Fact]
    public void Asking_again_closes_the_second_and_keeps_the_first()
    {
        Two();

        _page.ToggleSecond();

        Assert.Equal((false, true), (First.IsClosed, _engine.Last.IsClosed));
        Assert.False(_page.IsTwo);
    }

    [Fact]
    public void Reload_back_and_forward_move_both()
    {
        Two();

        _page.Reload();
        _page.Back();
        _page.Forward();

        Assert.Equal(["go " + Home, "reload", "back", "forward"], _engine.Last.Calls);
    }

    [Fact]
    public void A_new_address_moves_both()
    {
        Two();

        _page.AddressText = "localhost:5173/orders";
        _page.Open();

        Assert.Equal("go " + Home + "orders", _engine.Last.Calls[^1]);
    }

    [Fact]
    public void The_second_page_may_not_leave_this_computer()
    {
        Two();

        Assert.False(_engine.Last.Follow("https://example.com/"));
        Assert.Equal("The page wanted to go to example.com. Only addresses on this computer open here.", _page.Line);
    }

    [Fact]
    public void Leaving_the_workshop_ends_both_and_coming_back_opens_both()
    {
        Two();

        _page.SetShown(shown: false);
        Assert.True(_engine.Pages.All(static p => p.IsClosed));
        Assert.False(_page.IsTwo);

        _page.SetShown(shown: true);
        Assert.Equal(4, _engine.Pages.Count);
        Assert.True(_page.IsTwo);
    }

    [Fact]
    public void Nothing_is_marked_while_two_show()
    {
        Two();

        Assert.False(_page.CanMark);
    }
}
