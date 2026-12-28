using System.Globalization;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.LiveWall;

/// <content>A change of one session changes one pill. A pill is a button on the screen for as long as it is the same object.</content>
public sealed partial class PhoneWallTests
{
    private const int ManyPills = 40;

    [Fact]
    public async Task One_session_of_40_that_changes_changes_one_pill_and_builds_none()
    {
        using var wall = await Forty();
        var before = wall.Pills.ToList();
        var changed = Changes(wall);

        _sessions[20] = _sessions[20] with { State = "asking" };
        await wall.Refresh(Cancel);

        Assert.Equal(ManyPills, Same(before, wall.Pills));
        Assert.Equal(["t-20"], changed.Distinct(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(PhoneTone.Warning, wall.Pills[20].Tone);
    }

    [Fact]
    public async Task A_pick_among_40_changes_the_two_pills_it_is_about()
    {
        using var wall = await Forty();
        var before = wall.Pills.ToList();
        var changed = Changes(wall);

        wall.Select("claude-code/7");

        Assert.Equal(ManyPills, Same(before, wall.Pills));
        Assert.Equal(["t-0", "t-7"], changed.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal(7, wall.Pills.ToList().FindIndex(static p => p.IsSelected));
    }

    [Fact]
    public async Task A_session_that_comes_first_and_one_that_goes_keep_the_other_pills_in_the_read_order()
    {
        using var wall = await Forty();
        var before = wall.Pills.ToList();

        _sessions.RemoveAt(30);
        _sessions.Insert(0, Session("new"));
        await wall.Refresh(Cancel);

        Assert.Equal(ManyPills - 1, Same(before, wall.Pills));
        Assert.Equal(_sessions.Select(static s => s.Title!), wall.Pills.Select(static p => p.Name), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_renamed_session_keeps_its_pill_with_the_new_name()
    {
        using var wall = await Forty();
        var pill = wall.Pills[5];

        _sessions[5] = _sessions[5] with { Title = "renamed" };
        await wall.Refresh(Cancel);

        Assert.Same(pill, wall.Pills[5]);
        Assert.Equal("renamed", pill.Name);
    }

    [Fact]
    public async Task With_two_panes_a_page_turn_moves_the_pick_on_the_old_pills()
    {
        _sessions.AddRange([Session("a"), Session("b"), Session("c"), Session("d")]);
        using var wall = Wall();
        wall.SetWidth(866);
        wall.Show();
        await wall.Refresh(Cancel);
        var (first, last) = (wall.Pills[0], wall.Pills[3]);
        Assert.True(first.IsSelected);

        wall.Select("claude-code/d");

        Assert.Same(first, wall.Pills[0]);
        Assert.Same(last, wall.Pills[3]);
        Assert.False(first.IsSelected);
        Assert.True(last.IsSelected);
        Assert.Equal(2, wall.Pills.Count(static p => p.IsSelected));
    }

    [Fact]
    public async Task A_pill_says_its_name_its_state_in_words_and_that_it_is_picked()
    {
        _sessions.AddRange([Session("a"), Session("b", "asking"), Session("c", "idle")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        Assert.Equal(["t-a, Running, selected", "t-b, Asking", "t-c, Idle"], wall.Pills.Select(static p => p.Spoken), StringComparer.Ordinal);

        wall.Select("claude-code/b");
        Assert.Equal(["t-a, Running", "t-b, Asking, selected", "t-c, Idle"], wall.Pills.Select(static p => p.Spoken), StringComparer.Ordinal);

        // nobody hears from a session while the wall is off the screen, so no state is claimed
        wall.Hide();
        Assert.Equal(["t-a", "t-b, selected", "t-c"], wall.Pills.Select(static p => p.Spoken), StringComparer.Ordinal);
    }

    [Fact]
    public async Task A_state_that_changes_is_said_by_the_same_pill()
    {
        _sessions.AddRange([Session("a"), Session("b")]);
        using var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        var pill = wall.Pills[1];
        var changed = new List<string?>();
        pill.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        _sessions[1] = _sessions[1] with { State = "asking" };
        await wall.Refresh(Cancel);

        Assert.Same(pill, wall.Pills[1]);
        Assert.Equal("t-b, Asking", pill.Spoken);
        Assert.Contains(nameof(WallPill.Spoken), changed, StringComparer.Ordinal);

        changed.Clear();
        _sessions[1] = _sessions[1] with { Title = "Retry" };
        await wall.Refresh(Cancel);

        Assert.Equal("Retry, Asking", pill.Spoken);
        Assert.Contains(nameof(WallPill.Spoken), changed, StringComparer.Ordinal);

        changed.Clear();
        wall.Select("claude-code/b");

        Assert.Equal("Retry, Asking, selected", pill.Spoken);
        Assert.Contains(nameof(WallPill.Spoken), changed, StringComparer.Ordinal);
    }

    private async Task<PhoneWallViewModel> Forty()
    {
        _sessions.AddRange(Enumerable.Range(0, ManyPills).Select(static i => Session(i.ToString(CultureInfo.InvariantCulture))));
        var wall = Wall();
        wall.Show();
        await wall.Refresh(Cancel);
        Assert.Equal(ManyPills, wall.Pills.Count);
        return wall;
    }

    // The name of every pill that says something new from here on.
    private static List<string> Changes(PhoneWallViewModel wall)
    {
        var changed = new List<string>();
        foreach (var pill in wall.Pills)
        {
            pill.PropertyChanged += (_, _) => changed.Add(pill.Name);
        }

        return changed;
    }

    private static int Same(List<WallPill> before, IReadOnlyList<WallPill> after) => after.Count(pill => before.Exists(old => ReferenceEquals(old, pill)));
}
