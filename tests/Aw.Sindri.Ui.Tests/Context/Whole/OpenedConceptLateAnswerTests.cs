using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.Tests.Context.Concepts;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Tests.Context.Whole;

/// <summary>
/// The last tab pressed on an opened concept is the tab shown (#4641): a list answer that lands after the Pages tab was pressed leaves the Pages tab chosen, a list tab pressed
/// over the Pages tab hides the section at the press, and a pages answer that lands after its concept was left shows nothing and writes no seen key.
/// The answers are held with the fake's <see cref="FakeSindriApi.WholeMapGate"/>: a read that began while a gate was set waits for that gate.
/// </summary>
[Lane(TestLane.Unit)]
public sealed class OpenedConceptLateAnswerTests
{
    private const string Billing = "concept:billing";
    private const string Payroll = "concept:payroll";
    private const string Week = "surface:screen/week";
    private const string Availability = "surface:screen/availability";

    private static readonly string[] _pageNames = ["Time-off request", "Schedule week", "Availability"];

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    // The concept's member list as the server answers it: code rows and the keys of the concept's pages; the page nodes and their actions are not in a list answer.
    private static WholeMapView List(string tab, int page)
    {
        var map = PagesSectionTests.Scheduling();
        return map with
        {
            Nodes = [.. (map.Nodes ?? []).Where(static n => n.Kind == "code")],
            Edges = [],
            ConceptList = new WholeConceptList(tab, page, 3, 10, 6, 3, 1),
        };
    }

    private static RouteAnswer Json(WholeMapView view) => new(HttpStatusCode.OK, JsonSerializer.Serialize(view, SindriApiClient.Json));

    // A tab asks for the list; the concept asked without a tab is its own map, which holds the pages and their actions.
    private static RouteAnswer Answer(WholeMapQuery query) =>
        query.Concept is null ? ContextAnswers.WholeMap(query)
        : query.ConceptTab is { } tab ? Json(List(tab, query.Page))
        : Json(PagesSectionTests.Scheduling());

    private static void Rebuild(FakeSindriApi api, params string[] keys) =>
        api.ContextConceptsAnswer = _ => AConcepts.Served(AConcepts.Ok([AConcepts.Concept(Billing, "Billing") with { SuggestedPages = keys }, AConcepts.Concept(Payroll, "Payroll")]));

    // Billing's card says "1 new suggested page" (availability), then the owner opens Billing: its member list, the All tab, is on the stage.
    private static async Task<(ContextPageViewModel Page, Preferences Prefs, FakeSindriApi Api)> Opened()
    {
        var api = new FakeSindriApi { WholeMapAnswer = Answer };
        Rebuild(api, Week);
        var prefs = new Preferences(new InMemoryPreferencesStore());
        var page = await ConceptPage.Shown(api, prefs);
        Rebuild(api, Week, Availability);
        await page.ReadMapTop(Token);
        Expect.Equal("1 new suggested page", page.Concepts.Find(Billing)!.NewSuggestedText);

        await page.OpenConcept(Billing, Token);
        Expect.True(page.Whole.IsConceptList, "the opened concept shows its member list");
        return (page, prefs, api);
    }

    // The read the Code tab's press starts (ChooseTab raises ConceptListRequested and the page runs this read), held open; called here so the test can await its answer.
    private static (Task Read, TaskCompletionSource Hold) CodePressedAndHeld(ContextPageViewModel page, FakeSindriApi api)
    {
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        var read = page.OpenConceptList("code", 1, Token);
        api.WholeMapGate = null;
        return (read, hold);
    }

    private static IEnumerable<string> Selected(ContextPageViewModel page) => page.Whole.ConceptTabs.Where(static t => t.IsSelected).Select(static t => t.Key);

    private static async Task<IReadOnlyList<string>> Seen(Preferences prefs) =>
        [.. (await prefs.Load(Token)).SeenPages.Values.SelectMany(static keys => keys)];

    private static async Task ExpectNothingShownOrSeen(ContextPageViewModel page, Preferences prefs, string after)
    {
        await page.SeenWritten;
        var seen = await Seen(prefs);
        Expect.True(!page.Whole.ShowPages, after + ", the section shows");
        Expect.True(!seen.Contains(Availability, StringComparer.Ordinal), after + ", the seen store holds: " + string.Join(", ", seen));
        Expect.Equal("1 new suggested page", page.Concepts.Find(Billing)!.NewSuggestedText);
    }

    [Fact]
    public async Task The_Code_answer_that_lands_after_the_Pages_tab_was_pressed_leaves_the_Pages_tab_chosen()
    {
        var (page, prefs, api) = await Opened();
        var (code, hold) = CodePressedAndHeld(page, api);

        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;
        hold.SetResult();
        await code;
        await page.ConceptPagesRead;

        Expect.Equal((true, true), (page.Whole.IsPagesTab, page.Whole.ShowPages));
        Expect.Sequence(["pages"], Selected(page));
        Expect.Equal("code", page.Whole.ConceptTab);   // the list under the section is the Code list
        Expect.Sequence(_pageNames, page.Whole.Pages.Rows.Select(static r => r.Name));
        await page.SeenWritten;
        Expect.True((await Seen(prefs)).Contains(Availability, StringComparer.Ordinal), "the section showed Availability, yet the seen store does not hold it");
    }

    [Fact]
    public async Task The_pages_answer_that_lands_after_the_held_Code_answer_is_still_listed()
    {
        var (page, _, api) = await Opened();
        var (code, hold) = CodePressedAndHeld(page, api);
        var pagesHold = new TaskCompletionSource();
        api.WholeMapGate = pagesHold;

        page.Whole.ChooseTab("pages");
        var firstPagesRead = page.ConceptPagesRead;
        hold.SetResult();
        await code;
        Expect.Equal((true, true), (page.Whole.IsPagesTab, page.Whole.ShowPages));

        pagesHold.SetResult();
        await firstPagesRead;
        await page.ConceptPagesRead;

        Expect.Equal((true, true, false), (page.Whole.IsPagesTab, page.Whole.ShowPages, page.Whole.Pages.IsLoading));
        Expect.Sequence(["pages"], Selected(page));
        Expect.Sequence(_pageNames, page.Whole.Pages.Rows.Select(static r => r.Name));
    }

    [Fact]
    public async Task The_Code_tab_pressed_over_the_Pages_tab_hides_the_section_at_the_press_and_reads_selected_once_answered()
    {
        var (page, _, api) = await Opened();
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;

        page.Whole.ChooseTab("code");

        Expect.Equal((false, false), (page.Whole.IsPagesTab, page.Whole.ShowPages));   // before any answer
        Expect.Equal(("code", 1), (api.WholeMapAsked[^1].ConceptTab, api.WholeMapAsked[^1].Page));

        // The press's own read is not handed to the test: the same read asked again is awaited, and the held one is dropped as the older.
        api.WholeMapGate = null;
        await page.OpenConceptList("code", 1, Token);
        hold.SetResult();

        Expect.True(!page.Whole.ShowPages, "the section shows again after the Code list answered");
        Expect.Sequence(["code"], Selected(page));
    }

    [Fact]
    public async Task The_tab_on_screen_pressed_over_the_Pages_tab_while_the_Code_list_is_read_asks_for_its_own_list()
    {
        var (page, _, api) = await Opened();
        var (code, hold) = CodePressedAndHeld(page, api);
        page.Whole.ChooseTab("pages");
        await page.ConceptPagesRead;

        page.Whole.ChooseTab("all");

        Expect.Equal(("all", 1), (api.WholeMapAsked[^1].ConceptTab, api.WholeMapAsked[^1].Page));   // the Code read is the older one now: its answer is dropped
        hold.SetResult();
        await code;
        Expect.True(!page.Whole.ShowPages, "the section still shows after the All tab was chosen");
        Expect.Sequence(["all"], Selected(page));
    }

    [Fact]
    public async Task A_pages_answer_that_lands_after_the_concept_was_closed_shows_nothing_and_writes_no_seen_key()
    {
        var (page, prefs, api) = await Opened();
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        page.Whole.ChooseTab("pages");
        var read = page.ConceptPagesRead;
        api.WholeMapGate = null;

        page.CloseConcept();
        hold.SetResult();
        await read;

        await ExpectNothingShownOrSeen(page, prefs, "after the concept was closed");
    }

    [Fact]
    public async Task A_pages_answer_that_lands_after_a_second_concept_was_opened_shows_nothing_and_writes_no_seen_key()
    {
        var (page, prefs, api) = await Opened();
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        page.Whole.ChooseTab("pages");
        var read = page.ConceptPagesRead;
        api.WholeMapGate = null;

        page.CloseConcept();
        await page.OpenConcept(Payroll, Token);
        hold.SetResult();
        await read;

        Expect.Equal(Payroll, page.OpenedConceptId);
        Expect.Sequence(["all"], Selected(page));
        await ExpectNothingShownOrSeen(page, prefs, "after a second concept was opened");
    }

    [Fact]
    public async Task A_pages_answer_that_lands_after_the_repo_filter_changed_shows_nothing_and_writes_no_seen_key()
    {
        var (page, prefs, api) = await Opened();
        var hold = new TaskCompletionSource();
        api.WholeMapGate = hold;
        page.Whole.ChooseTab("pages");
        var read = page.ConceptPagesRead;
        api.WholeMapGate = null;

        await page.PickRepo("other-repo", Token);
        hold.SetResult();
        await read;
        await page.SeenWritten;

        var seen = await Seen(prefs);
        Expect.Equal("other-repo", page.SelectedRepo);
        Expect.True(!page.Whole.ShowPages, "after the repo filter changed, the section shows");
        Expect.Sequence([], page.Whole.Pages.Rows.Select(static r => r.Name));
        Expect.True(!seen.Contains(Availability, StringComparer.Ordinal), "after the repo filter changed, the seen store holds: " + string.Join(", ", seen));
    }
}
