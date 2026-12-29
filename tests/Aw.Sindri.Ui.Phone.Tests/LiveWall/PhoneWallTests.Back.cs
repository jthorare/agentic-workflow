using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

// Coming back to the wall: a session that ended meanwhile is named once, and it is not the one that stands in front.
public sealed partial class PhoneWallTests
{
    // what the frame does when the person goes to another tab or page, or when the link drops under the wall
    private static void LeaveAndReturn(PhoneWallViewModel wall, bool linkLost)
    {
        if (linkLost)
        {
            wall.LinkLost();
            wall.Keep(picture: true);
            wall.Hide();
            wall.Keep(picture: false);
        }
        else
        {
            wall.Hide();
        }

        wall.Show();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_session_that_ended_while_the_wall_was_away_gives_its_place_to_a_running_one(bool linkLost)
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        _sessions.RemoveAt(0);

        LeaveAndReturn(wall, linkLost);
        await wall.Refresh(Cancel);

        Assert.Equal(["b"], Streaming, StringComparer.Ordinal);
        Assert.Equal(["t-b"], wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
        Assert.Equal("t-a ended", wall.Gone);
    }

    [Fact]
    public async Task With_no_other_session_the_wall_offers_a_start_and_names_the_one_that_ended()
    {
        _sessions.Add(Session("a"));
        using var wall = Wall();
        wall.StartAgent = new PhoneCommand(static () => { });
        wall.Show();
        await wall.Refresh(Cancel);
        _sessions.Clear();

        LeaveAndReturn(wall, linkLost: false);
        await wall.Refresh(Cancel);

        Assert.Empty(wall.Panes);
        Assert.Equal((PhoneWallViewModel.NoSessions, true, "t-a ended"), (wall.Message, wall.OffersStart, wall.Gone));
    }

    [Fact]
    public async Task The_ended_session_is_named_once()
    {
        _sessions.AddRange([Session("a"), Session("b"), Session("c")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        _sessions.RemoveAt(0);
        LeaveAndReturn(wall, linkLost: false);
        await wall.Refresh(Cancel);
        await wall.Refresh(Cancel);
        Assert.Equal("t-a ended", wall.Gone);

        wall.Select("claude-code/c");
        Assert.Equal(string.Empty, wall.Gone);

        _sessions.RemoveAt(1);
        LeaveAndReturn(wall, linkLost: false);
        await wall.Refresh(Cancel);
        LeaveAndReturn(wall, linkLost: false);
        await wall.Refresh(Cancel);
        Assert.Equal(string.Empty, wall.Gone);
    }

    [Fact]
    public async Task A_session_that_ends_after_the_return_has_been_read_stays_where_it_is()
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        LeaveAndReturn(wall, linkLost: false);
        await wall.Refresh(Cancel);

        _sessions.RemoveAt(0);
        await wall.Refresh(Cancel);

        Assert.Equal("Ended", wall.Panes[0].State);
        Assert.Equal(string.Empty, wall.Gone);
    }

    // why: a read that was out when the wall came back was asked before the session ended
    [Fact]
    public async Task A_read_asked_before_the_return_does_not_count_as_the_first_one_since()
    {
        using var wall = HeldWall();
        wall.Show();
        var first = wall.Refresh(Cancel);
        _held[0].SetResult(Listed(Session("a"), Session("b")));
        await first;
        var before = wall.Refresh(Cancel);

        LeaveAndReturn(wall, linkLost: false);
        _held[1].SetResult(Listed(Session("a"), Session("b")));
        await before;
        var after = wall.Refresh(Cancel);
        _held[2].SetResult(Listed(Session("b")));
        await after;

        Assert.Equal(["t-b"], wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
        Assert.Equal("t-a ended", wall.Gone);
    }

    [Fact]
    public async Task The_clock_asks_for_no_read_while_one_is_out()
    {
        using var wall = HeldWall();
        wall.Show();
        var asked = wall.Reload.Run();

        _clock.Advance(PhoneWallViewModel.Every);
        _ = Assert.Single(_held);

        _held[0].SetResult(Listed(Session("a")));
        await asked;
        _clock.Advance(PhoneWallViewModel.Every);
        Assert.Equal(2, _held.Count);
    }
}
