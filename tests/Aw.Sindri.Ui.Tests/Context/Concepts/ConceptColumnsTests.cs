using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context.Concepts;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>
/// The concept list as a table (#5229): each row gives its columns a bare count, the words stay in the tooltip and the accessible name,
/// who set a concept reads once per group, and "Pages in no concept (N)" belongs to the list.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class ConceptColumnsTests
{
    private const string LongName = "Shift swap approvals for agency staff across every site, ward and on-call rota in the region";

    private static readonly MapRebuildView _idle = new(MapRebuildPhases.Idle, Progress: null, RetryAt: null, Stale: false, Failed: null);

    private static PinView Pin(string id, string name) => new(id, name, "def of " + name, [], [], FolderRules: 0, "profile", "approved", Change: null);

    private static ConceptLayerViewModel Layer(ContextConceptsView view, IReadOnlyDictionary<string, int>? newSuggested = null, PinView[]? pins = null)
    {
        var layer = new ConceptLayerViewModel(_ => { });
        layer.WirePins(_ => { }, () => "api", TimeZoneInfo.Utc);
        layer.Show(view, newSuggested);
        if (pins is not null)
        {
            layer.ShowPins(new PinsView(1, "api", "file-h", "v1", pins, _idle));
        }

        return layer;
    }

    [Fact]
    public void The_suggested_pages_column_is_empty_for_none_and_a_bare_count_for_one_and_for_twenty_four()
    {
        var layer = Layer(
            AConcepts.Ok([AConcepts.Concept("concept:auth", "Auth", code: 40), AConcepts.Concept("concept:billing", "Billing", code: 12), AConcepts.Concept("concept:notify", "Notify", code: 7)]),
            new Dictionary<string, int>(StringComparer.Ordinal) { ["concept:billing"] = 1, ["concept:notify"] = 24 },
            pins: []);

        Assert.Equal([string.Empty, "1", "24"], [.. layer.Tiles.Select(t => t.NewSuggestedCount)]);
        Assert.Equal(
            ["Auth, 40 files. Press Enter to open.", "Billing, 12 files, 1 new suggested page. Press Enter to open.", "Notify, 7 files, 24 new suggested pages. Press Enter to open."],
            [.. layer.Tiles.Select(t => t.AccessibleName)]);
    }

    [Fact]
    public void The_files_column_is_a_bare_count_and_zero_for_a_concept_with_no_files()
    {
        var layer = Layer(AConcepts.Ok([AConcepts.Concept("concept:empty", "Empty", code: 0), AConcepts.Concept("concept:one", "One", code: 1), AConcepts.Concept("concept:big", "Big", code: 1234)]), pins: []);

        Assert.Equal(["0", "1", "1234"], [.. layer.Tiles.Select(t => t.FilesCount)]);
        Assert.Equal(["no files yet", "1 file", "1234 files"], [.. layer.Tiles.Select(t => t.FilesText)]);
    }

    [Fact]
    public void The_changed_column_is_the_day_alone()
    {
        var dated = AConcepts.Concept("concept:auth", "Auth") with { LastChanged = new DateTimeOffset(2026, 11, 13, 9, 0, 0, TimeSpan.Zero) };
        var layer = Layer(AConcepts.Ok([dated, AConcepts.Concept("concept:billing", "Billing")]), pins: []);

        Assert.Equal(["13 Nov", string.Empty], [.. layer.Tiles.Select(t => t.ChangedDay)]);
    }

    [Fact]
    public void A_long_name_is_whole_in_the_tooltip_and_the_accessible_name()
    {
        var layer = Layer(AConcepts.Ok([AConcepts.Concept("concept:swaps", LongName, "Who may swap a shift.", code: 3)]), pins: []);
        var tile = layer.Tiles[0];

        Assert.StartsWith(LongName + Environment.NewLine + "Who may swap a shift.", tile.Tip, StringComparison.Ordinal);
        Assert.Equal(LongName + ", 3 files. Press Enter to open.", tile.AccessibleName);
    }

    [Fact]
    public void Who_set_a_concept_reads_once_over_the_first_row_of_each_group()
    {
        var layer = Layer(
            AConcepts.Ok(
                [AConcepts.Concept("concept:auth", "Auth"), AConcepts.Concept("concept:rota", "Rota"), AConcepts.Concept("concept:billing", "Billing", source: "override"), AConcepts.Concept("concept:notify", "Notify", source: "override")],
                AConcepts.Other(code: 5)),
            pins: [Pin("notify", "Notify"), Pin("billing", "Billing")]);

        Assert.Equal(["Notify", "Billing", "Auth", "Rota", "Other"], [.. layer.Tiles.Select(t => t.Name)]);
        Assert.Equal(["Set by a person", string.Empty, "Suggested", string.Empty, string.Empty], [.. layer.Tiles.Select(t => t.GroupHead)]);
        Assert.Equal([false, false, false, false, true], [.. layer.Tiles.Select(t => t.GroupGap)]);
    }

    [Fact]
    public void Every_row_keeps_its_source_in_its_tooltip_and_its_accessible_name()
    {
        var layer = Layer(
            AConcepts.Ok([AConcepts.Concept("concept:auth", "Auth", code: 40), AConcepts.Concept("concept:billing", "Billing", code: 12, source: "override"), AConcepts.Concept("concept:notify", "Notify", code: 7, source: "override")]),
            pins: [Pin("notify", "Notify"), Pin("billing", "Billing")]);

        Assert.Equal(["Set by a person", "Set by a person", "Suggested"], [.. layer.Tiles.Select(t => t.MarkText)]);
        Assert.All(layer.Tiles, t => Assert.EndsWith(t.MarkText, t.Tip, StringComparison.Ordinal));
        Assert.Equal("Billing, 12 files, Set by a person. Press Enter to open.", layer.Tiles[1].AccessibleName);
        Assert.Equal("Auth, 40 files, Suggested. Press Enter to open.", layer.Tiles[2].AccessibleName);
    }

    [Fact]
    public void A_search_that_drops_the_first_row_of_a_group_gives_the_group_head_to_the_next_one()
    {
        var layer = Layer(
            AConcepts.Ok([AConcepts.Concept("concept:auth", "Auth"), AConcepts.Concept("concept:billing", "Billing", source: "override"), AConcepts.Concept("concept:notify", "Notify", source: "override")]),
            pins: [Pin("notify", "Notify"), Pin("billing", "Billing")]);

        layer.ApplySearch(new HashSet<string>(StringComparer.Ordinal) { "concept:billing", "concept:auth" });

        Assert.Equal(["Billing", "Auth"], [.. layer.Tiles.Select(t => t.Name)]);
        Assert.Equal(["Set by a person", "Suggested"], [.. layer.Tiles.Select(t => t.GroupHead)]);

        Assert.True(layer.EndSearch());
        Assert.Equal(["Set by a person", string.Empty, "Suggested"], [.. layer.Tiles.Select(t => t.GroupHead)]);
    }

    [Fact]
    public void No_group_head_reads_while_nothing_is_pinned_or_the_server_has_no_pins_route()
    {
        IReadOnlyList<ContextConcept> concepts = [AConcepts.Concept("concept:auth", "Auth"), AConcepts.Concept("concept:billing", "Billing", source: "override"), AConcepts.Concept("concept:notify", "Notify")];
        var noPinsRoute = Layer(AConcepts.Ok(concepts));
        var nothingPinned = Layer(AConcepts.Ok([AConcepts.Concept("concept:auth", "Auth"), AConcepts.Concept("concept:notify", "Notify")]), pins: []);

        Assert.All(noPinsRoute.Tiles, t => Assert.Equal((string.Empty, false), (t.GroupHead, t.GroupGap)));
        Assert.Equal("Set by a person", noPinsRoute.Tiles[1].MarkText);   // the server's order mixes the sources, so the source stays on the row's tooltip and name
        Assert.All(nothingPinned.Tiles, t => Assert.Equal((string.Empty, false), (t.GroupHead, t.GroupGap)));
    }

    [Fact]
    public async Task The_list_carries_the_pages_in_no_concept_link_with_the_count_the_concepts_read_gave()
    {
        var page = await ConceptPage.Shown(ConceptPage.Serving(AConcepts.Three() with { PagesInNoConcept = 12 }));

        Assert.Equal((true, Labels.ContextPagesNoConceptLink(12)), (page.Concepts.ShowNoConceptLink, page.Concepts.NoConceptLinkText));
    }

    [Theory]
    [InlineData(0)]
    [InlineData(null)]
    public async Task The_list_has_no_link_when_no_page_is_in_no_concept(int? count)
    {
        var page = await ConceptPage.Shown(ConceptPage.Serving(AConcepts.Three() with { PagesInNoConcept = count }));

        Assert.Equal((false, string.Empty), (page.Concepts.ShowNoConceptLink, page.Concepts.NoConceptLinkText));
    }

    [Fact]
    public void The_link_changes_with_the_count_and_tells_the_view()
    {
        var layer = Layer(AConcepts.Three());
        List<string?> changed = [];
        layer.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        layer.SetPagesInNoConcept(3);
        layer.SetPagesInNoConcept(3);
        var shown = layer.NoConceptLinkText;
        layer.SetPagesInNoConcept(0);

        Assert.Equal(("Pages in no concept (3)", false), (shown, layer.ShowNoConceptLink));
        Assert.Equal(2, changed.Count(n => string.Equals(n, nameof(ConceptLayerViewModel.NoConceptLinkText), StringComparison.Ordinal)));
    }
}
