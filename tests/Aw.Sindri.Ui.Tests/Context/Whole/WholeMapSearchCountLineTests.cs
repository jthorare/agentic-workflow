using System.Globalization;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>The whole map's count line follows a search: its first number is the number of cards the search draws, not the whole map's total (issue 4306).</summary>
[Lane(TestLane.Unit)]
public sealed class WholeMapSearchCountLineTests
{
    private static readonly TimeZoneInfo _utc = TimeZoneInfo.Utc;

    private static WholeMapViewModel Show(string name)
    {
        var map = new WholeMapViewModel(() => _utc);
        map.Show(WholeMapLayoutTests.Draft(name));
        return map;
    }

    private static MapSearchHit Hit(string key) => new(key, "feature", key, Area: null);

    [Fact]
    public void The_count_line_counts_what_a_search_draws()
    {
        var map = Show("nodes-small");
        var whole = map.Geometry!.Nodes.Count;

        map.ApplySearch([Hit("feature:tabs.tab-groups")], hitAreas: [], zoomed: false);

        var shown = map.Shown!;
        Assert.DoesNotContain(shown.Nodes, n => string.Equals(n.Key, "thing:pane-layout", StringComparison.Ordinal));
        Assert.True(shown.Nodes.Count < whole);
        Assert.StartsWith(shown.Nodes.Count.ToString(CultureInfo.InvariantCulture) + " ", map.SizeText, StringComparison.Ordinal);
    }
}
