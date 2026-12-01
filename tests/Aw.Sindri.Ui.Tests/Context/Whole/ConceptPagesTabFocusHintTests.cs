using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Context.Concepts;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.ViewModels.Context.Whole;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>The Pages tab of an opened concept (#4654): Esc on a node panel never sends focus to a list row that is hidden, and the footer hint names the keys that work there.</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptPagesTabFocusHintTests
{
    private const string PagesTab = "pages";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static WholeMapView List() =>
        PagesSectionTests.Scheduling() with { ConceptList = new WholeConceptList("all", 1, 1, 10, 6, 3, 1) };

    [Fact]
    public void Esc_on_the_node_panel_returns_no_focus_while_the_Pages_tab_hides_the_list()
    {
        var map = new WholeMapViewModel(() => TimeZoneInfo.Utc);
        map.EnterConcept("Self scheduling", "concept:scheduling");
        map.Show(List());
        var returned = new List<string>();
        map.FocusReturned += (_, e) => returned.Add(e.Value);
        map.ChooseItem(map.Items[0]);
        _ = map.Panel.Open("code:web/src/SubmitButton.tsx", Token);
        map.ChooseTab(PagesTab);

        Expect.True(map.Panel.Close(), "the panel was open");

        Expect.Equal(0, returned.Count);
    }

    [Fact]
    public async Task The_footer_hint_on_the_Pages_tab_is_the_Pages_hint_and_a_list_tab_brings_the_list_hint_back()
    {
        var api = new FakeSindriApi
        {
            WholeMapAnswer = query => query.Concept is null
                ? ContextAnswers.WholeMap(query)
                : new RouteAnswer(System.Net.HttpStatusCode.OK, JsonSerializer.Serialize(List(), SindriApiClient.Json)),
        };
        api.ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept("concept:billing", "Billing")]));
        var page = await ConceptPage.Shown(api, new Preferences(new InMemoryPreferencesStore()));
        await page.OpenConcept("concept:billing", Token);
        var listHint = page.KeyHints;
        var changed = new List<string?>();
        page.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        page.Whole.ChooseTab(PagesTab);

        Expect.Equal(Labels.ContextKeysPages, page.KeyHints);
        Expect.True(changed.Contains(nameof(page.KeyHints), StringComparer.Ordinal), "the hint line was not told to redraw");
        page.Whole.ChooseTab("all");
        Expect.Equal(listHint, page.KeyHints);
    }
}
