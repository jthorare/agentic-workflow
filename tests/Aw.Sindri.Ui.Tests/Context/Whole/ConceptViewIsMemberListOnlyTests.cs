using System.Reflection;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// An opened concept shows its member list and its Pages tab, and nothing else (#4639): the Why, Product and Code band drill has no way in since the member list opened first, so its surface is gone.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConceptViewIsMemberListOnlyTests
{
    private static readonly string[] _drillMembers =
    [
        "DrillInto",
        "ExitDrill",
        "IsDrilled",
        "BandButtons",
        "ShowBandButtons",
        "ShowCross",
        "ShowOwn",
        "LaneTitleClicked",
    ];

    [Fact]
    public void The_whole_map_view_model_has_no_band_drill_surface()
    {
        const BindingFlags all = BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.DeclaredOnly;
        var members = typeof(WholeMapViewModel).GetMembers(all).Select(static m => m.Name).ToHashSet(StringComparer.Ordinal);
        List<string> left = [.. _drillMembers.Where(members.Contains)];
        if (typeof(WholeMapViewModel).Assembly.GetTypes().Any(static t => string.Equals(t.Name, "WholeMapBandDrill", StringComparison.Ordinal)))
        {
            left.Add("WholeMapBandDrill (type)");
        }

        Expect.True(left.Count == 0, "band drill leftovers: " + string.Join(", ", left));
    }

    [Fact]
    public void The_concept_view_shows_pages_only_on_the_Pages_tab()
    {
        var map = new WholeMapViewModel(() => TimeZoneInfo.Utc);
        map.EnterConcept("Self scheduling", "concept:scheduling");
        map.Show(PagesSectionTests.Scheduling() with { ConceptList = new WholeConceptList("all", 1, 1, 10, 6, 3, 1) });

        var onAll = map.ShowPages;
        map.ChooseTab("pages");
        var onPages = map.ShowPages;

        Expect.Equal((false, true), (onAll, onPages));
    }
}
