using System.Text;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Home;

namespace Aw.Sindri.Ui.Tests.Home;

/// <summary>The owner and minion split of Home (control-plane hardening PR 2): routine agent coordination never counts in the owner's tabs and reads under its own Minion tab.</summary>
[Lane(TestLane.Unit)]
public sealed class HomeMinionTabTests
{
    private const string Minion = "lane:recycle:ideas";
    private static readonly DateTimeOffset _now = new(2026, 11, 12, 9, 10, 0, TimeSpan.Zero);

    private static HomeView Owner() => AwJson.Deserialize<HomeView>(Encoding.UTF8.GetBytes(GoldenFiles.Api("home", "fixture")), SindriApiClient.Json).Value with { Sources = null };

    // The same page served the way the API serves it now: the minion queue's rows come from the channel=minion read, not from the owner's.
    private static (HomeView Owner, HomeView Minion) Split()
    {
        var page = Owner();
        var minion = page.NeedsYou.Single(r => string.Equals(r.Id, Minion, StringComparison.Ordinal)) with { Channel = "minion" };
        return (page with { NeedsYou = [.. page.NeedsYou.Where(r => !string.Equals(r.Id, Minion, StringComparison.Ordinal))] }, page with { NeedsYou = [minion], Moving = [] });
    }

    [Fact]
    public void A_minion_row_shows_only_under_the_Minion_tab_and_no_owner_tab_counts_it()
    {
        var (owner, minion) = Split();
        var home = new HomeRowsViewModel();

        home.Show([owner], _now, zone: null, minion: [minion]);

        Assert.Equal(
            [(HomeSplit.All, 5), (HomeSplit.Reviews, 3), (HomeSplit.Messages, 1), (HomeSplit.Work, 0), (HomeSplit.Agents, 1), (HomeSplit.Minion, 1)],
            home.Tabs.Select(t => (t.Split, t.Count)));
        Assert.DoesNotContain(Assert.Single(home.Groups).Rows, static r => string.Equals(r.Key, Minion, StringComparison.Ordinal));

        home.Select(HomeSplit.Minion);

        var group = Assert.Single(home.Groups);
        Assert.Equal(Minion, Assert.Single(group.Rows).Key, StringComparer.Ordinal);
        Assert.Contains("Minion", group.Heading, StringComparison.Ordinal);
        Assert.NotEqual("Needs you", group.Heading, StringComparer.Ordinal);
    }

    [Fact]
    public void Without_a_minion_row_there_is_no_Minion_tab()
    {
        var home = new HomeRowsViewModel();

        home.Show([Owner()], _now);

        Assert.DoesNotContain(home.Tabs, static t => t.Split == HomeSplit.Minion);
    }

    [Fact]
    public void A_selected_Minion_tab_that_empties_falls_back_to_All()
    {
        var (owner, minion) = Split();
        var home = new HomeRowsViewModel();
        home.Show([owner], _now, zone: null, minion: [minion]);
        home.Select(HomeSplit.Minion);

        home.Show([owner], _now);

        Assert.Equal(HomeSplit.All, Assert.Single(home.Tabs, static t => t.IsSelected).Split);
        Assert.DoesNotContain(home.Tabs, static t => t.Split == HomeSplit.Minion);
    }
}
