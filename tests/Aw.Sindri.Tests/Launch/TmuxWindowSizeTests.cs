using Aw.Kernel.Testing;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Infrastructure.Launch;

namespace Aw.Sindri.Tests.Launch;

/// <summary>Which size a window goes back to when the views that resized it leave. <see cref="TmuxPaneSizeTests"/> shows the same on a real tmux, by hand only.</summary>
[Lane(TestLane.Unit)]
public sealed class TmuxWindowSizeTests
{
    private static readonly HostSize _original = new(120, 36);
    private static readonly HostSize _phone = new(45, 30);
    private static readonly HostSize _computer = new(100, 40);
    private readonly object _one = new();
    private readonly object _two = new();

    [Fact]
    public void The_size_from_before_the_first_view_comes_back_after_the_last()
    {
        var window = new TmuxWindowSize();
        window.Gave(_one, _original, _phone);
        window.Gave(_two, _phone, _phone);   // the same phone, back before its dead view was noticed

        Assert.Equal((null, false), window.Left(_one, _phone));
        window.Gave(_two, _phone, _computer);

        Assert.Equal((_original, true), window.Left(_two, _computer));
    }

    [Fact]
    public void The_view_that_stays_gets_its_own_size_back()
    {
        var window = new TmuxWindowSize();
        window.Gave(_one, _original, _computer);
        window.Gave(_two, _computer, _phone);

        Assert.Equal((_computer, false), window.Left(_two, _phone));
        Assert.Equal((_original, true), window.Left(_one, _computer));
    }

    [Fact]
    public void A_size_someone_else_gave_last_stays()
    {
        var window = new TmuxWindowSize();
        window.Gave(_one, _original, _phone);

        Assert.Equal((null, false), window.Left(_one, new HostSize(90, 25)));
    }

    [Fact]
    public void A_size_someone_else_gave_stays_even_when_it_is_one_a_view_gave_before()
    {
        var window = new TmuxWindowSize();
        window.Gave(_one, _original, _computer);
        window.Gave(_two, _computer, _phone);

        Assert.Equal((null, false), window.Left(_two, _computer));   // someone else chose the computer's size
        Assert.Equal((null, false), window.Left(_one, _computer));
    }

    [Fact]
    public void The_view_that_gave_the_size_keeps_it_when_the_older_one_leaves_first()
    {
        var window = new TmuxWindowSize();
        window.Gave(_one, _original, _computer);
        window.Gave(_two, _computer, _phone);

        Assert.Equal((null, false), window.Left(_one, _phone));
        Assert.Equal((_original, true), window.Left(_two, _phone));
    }

    [Fact]
    public void A_size_someone_else_gave_between_two_views_is_the_one_to_go_back_to()
    {
        var window = new TmuxWindowSize();
        var theirs = new HostSize(90, 25);
        window.Gave(_one, _original, _phone);
        window.Gave(_two, theirs, _computer);

        Assert.Equal((null, false), window.Left(_one, _computer));
        Assert.Equal((theirs, true), window.Left(_two, _computer));
    }

    [Fact]
    public void A_view_that_never_gave_a_size_changes_nothing()
    {
        var window = new TmuxWindowSize();
        window.Gave(_one, _original, _phone);

        Assert.Equal((null, false), window.Left(_two, _phone));
        Assert.Equal((_original, true), window.Left(_one, _phone));
    }

    [Fact]
    public void A_window_whose_size_tmux_did_not_say_is_left_as_it_is()
    {
        var window = new TmuxWindowSize();
        window.Gave(_one, found: null, _phone);

        Assert.Equal((null, true), window.Left(_one, _phone));
    }

    [Fact]
    public void Views_of_one_window_share_it_until_the_last_one_leaves()
    {
        var sizes = new TmuxWindowSizes();
        var target = new TerminalTarget("launch", SocketIsPath: false, "sindri-1", "%1", Foreign: false);
        var window = sizes.Enter(target, server: 7);

        Assert.Same(window, sizes.Enter(target, server: 7));
        Assert.NotSame(window, sizes.Enter(target, server: 8));   // the server was started again: another window
        sizes.Leave(target, server: 7);
        Assert.Same(window, sizes.Enter(target, server: 7));
        sizes.Leave(target, server: 7);
        sizes.Leave(target, server: 7);
        Assert.NotSame(window, sizes.Enter(target, server: 7));
    }

    [Fact]
    public void One_server_is_one_server_however_its_socket_is_written()
    {
        var sizes = new TmuxWindowSizes();
        var named = new TerminalTarget("launch", SocketIsPath: false, "sindri-1", "sindri-1", Foreign: false);
        var pathed = new TerminalTarget("/tmp/tmux-1/launch", SocketIsPath: true, "sindri-1", "%1", Foreign: false);
        var window = sizes.Enter(named, server: 7);

        Assert.Same(window, sizes.Enter(pathed, server: 7));
        sizes.Leave(pathed, server: 7);
        Assert.Same(window, sizes.Enter(pathed, server: 7));
        sizes.Leave(named, server: 7);
        sizes.Leave(pathed, server: 7);
        Assert.NotSame(window, sizes.Enter(named, server: 7));
    }

    [Fact]
    public void Two_sockets_whose_server_is_not_known_stay_two_windows()
    {
        var sizes = new TmuxWindowSizes();
        var one = new TerminalTarget("one", SocketIsPath: false, "work", "work", Foreign: false);
        var other = new TerminalTarget("other", SocketIsPath: false, "work", "work", Foreign: false);

        Assert.NotSame(sizes.Enter(one, server: 0), sizes.Enter(other, server: 0));
    }
}
