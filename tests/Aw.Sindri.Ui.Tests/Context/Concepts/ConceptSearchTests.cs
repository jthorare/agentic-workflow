using System.Text.Json.Nodes;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>The concept search keeps exactly what it matches, and a question's suggestions are never counted as matches (#1699).</summary>
[Lane(TestLane.Unit)]
public sealed class ConceptSearchTests
{
    private const string Suggested = "surface:command/switch-tab";

    private const string Question = "manager schedule drag and drop shifts";

    private const string Searching = "Searching…";

    private static string Tabs { get; } = (string)GoldenFiles.Node("context-lenses", "map-tabs")["anchor"]!["key"]!;   // why: the golden names its anchor

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Concept_search_keeps_only_the_matching_concepts_not_the_ones_they_link_to()
    {
        var page = await ConceptPage.Shown(ConceptPage.Serving(AConcepts.Three()));   // why: Self scheduling and Billing are linked

        page.AnchorText = "Billing";
        await page.Submit(Token);

        Expect.Sequence(["Billing"], page.Concepts.Tiles.Select(t => t.Name));
    }

    [Fact]
    public async Task Concept_search_with_no_match_shows_no_concepts_and_says_no_matches()
    {
        var located = JsonNode.Parse(GoldenFiles.Api("context-whole", "locate"))!;   // why: the golden is a JSON object
        foreach (var entry in located["located"]!.AsArray())   // why: the golden lists what it located
        {
            entry!["concept"] = new JsonArray("concept:sync");   // why: every located entry is an object
        }

        var api = ConceptPage.Serving(AConcepts.Three());
        api.QueryAnswer = _ => FakeSindriApi.QueryAnchorsBody([], [Suggested]);
        api.WholeMapAnswer = query => query.Locate.Contains(Suggested, StringComparer.Ordinal) ? new RouteAnswer(System.Net.HttpStatusCode.OK, located.ToJsonString()) : ContextAnswers.WholeMap(query);
        var page = await ConceptPage.Shown(api);

        page.AnchorText = "zebra crossing";
        await page.Submit(Token);

        Expect.Equal((0, true, Labels.ContextSearchNoMatches), (page.Concepts.Tiles.Count, page.Concepts.NoMatches, page.SearchNote));
    }

    [Fact]
    public async Task Clearing_the_concept_search_restores_every_concept()
    {
        var page = await ConceptPage.Shown(ConceptPage.Serving(AConcepts.Three()));
        page.AnchorText = "Billing";
        await page.Submit(Token);

        page.ClearSearch();

        Expect.Sequence(["Self scheduling", "Billing", "Sync", "Other"], page.Concepts.Tiles.Select(t => t.Name));
    }

    [Fact]
    public async Task A_newer_concept_search_wins_over_an_older_one_still_in_flight()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = ConceptPage.Serving(AConcepts.Three());
        var page = await ConceptPage.Shown(api);
        api.QueryGate = gate;
        page.AnchorText = "Self scheduling";
        var older = page.Submit(Token);
        api.QueryGate = null;

        page.AnchorText = "Billing";
        await page.Submit(Token);
        _ = gate.TrySetResult();
        await older;

        Expect.Sequence(["Billing"], page.Concepts.Tiles.Select(t => t.Name));
    }

    [Fact]
    public async Task A_background_refresh_keeps_the_concept_search()
    {
        var page = await ConceptPage.Shown(ConceptPage.Serving(AConcepts.Three()));
        page.AnchorText = "Billing";
        await page.Submit(Token);

        await page.Opened(Token);   // why: the shell's re-read on connect

        Expect.Equal((true, 1), (page.Concepts.SearchActive, page.Concepts.Tiles.Count));
    }

    [Fact]
    public async Task A_question_with_only_suggestions_is_not_a_match_on_the_whole_map()
    {
        var api = new FakeSindriApi { QueryAnswer = _ => FakeSindriApi.QueryAnchorsBody([], [Suggested]) };
        var page = await ConceptPage.Made(api);
        await page.Opened(Token);

        page.AnchorText = Question;
        await page.Submit(Token);

        Assert.DoesNotContain(api.ContextLog, entry => string.Equals(entry, $"lenses:{Suggested}", StringComparison.Ordinal));
        Assert.Contains(api.ContextLog, entry => string.Equals(entry, "lenses:manager schedule drag and drop shifts", StringComparison.Ordinal));
    }

    [Fact]
    public async Task A_concept_search_says_searching_until_its_answer_is_drawn()
    {
        var api = ConceptPage.Serving(AConcepts.Three());
        var page = await ConceptPage.Shown(api);
        var notes = new List<string>();   // why: what a bound view reads on each change event
        var shown = new List<bool>();
        page.PropertyChanged += (_, e) =>
        {
            if (string.Equals(e.PropertyName, nameof(page.SearchNote), StringComparison.Ordinal))
            {
                notes.Add(page.SearchNote);
            }
            else if (string.Equals(e.PropertyName, nameof(page.HasSearchNote), StringComparison.Ordinal))
            {
                shown.Add(page.HasSearchNote);
            }
        };
        var (gate, search) = Held(api, page, "Billing");

        Expect.Equal((Searching, true), (page.SearchNote, page.HasSearchNote));
        Expect.Equal((Searching, true), (notes[^1], shown[^1]));

        gate.SetResult();
        await search;

        Expect.Equal((string.Empty, false), (page.SearchNote, page.HasSearchNote));
        Expect.Equal((string.Empty, false), (notes[^1], shown[^1]));
        Expect.Sequence(["Billing"], page.Concepts.Tiles.Select(t => t.Name));
    }

    [Fact]
    public async Task A_new_search_replaces_an_older_no_matches_note_while_it_runs()
    {
        var api = ConceptPage.Serving(AConcepts.Three());
        var page = await ConceptPage.Shown(api);
        page.AnchorText = "zebra crossing";
        await page.Submit(Token);
        Expect.Equal(Labels.ContextSearchNoMatches, page.SearchNote);

        var (gate, search) = Held(api, page, "Billing");

        Expect.Equal(Searching, page.SearchNote);

        gate.SetResult();
        await search;

        Expect.Equal(string.Empty, page.SearchNote);
    }

    [Fact]
    public async Task A_refused_question_on_the_map_ends_the_searching_note()
    {
        var api = new FakeSindriApi();
        var page = await ConceptPage.Made(api);
        var (gate, search) = Held(api, page, Question);

        Expect.Equal((Searching, true), (page.SearchNote, page.HasSearchNote));

        gate.SetResult();
        await search;

        Expect.Equal((string.Empty, false, true), (page.SearchNote, page.HasSearchNote, page.HasProblem));
    }

    [Fact]
    public async Task An_anchor_read_on_the_map_says_searching_until_the_map_is_drawn()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = new FakeSindriApi { LensesGate = gate };
        var page = await ConceptPage.Made(api);
        page.AnchorText = Tabs;
        var search = page.Submit(Token);

        Expect.Equal((Searching, false), (page.SearchNote, page.HasStack));

        gate.SetResult();
        await search;

        Expect.Equal((string.Empty, true), (page.SearchNote, page.HasStack));
    }

    [Fact]
    public async Task An_older_search_that_ends_late_leaves_the_newer_searchs_note()
    {
        var api = ConceptPage.Serving(AConcepts.Three());
        var page = await ConceptPage.Shown(api);
        var (olderGate, older) = Held(api, page, "Self scheduling");
        var (newerGate, newer) = Held(api, page, "Billing");

        olderGate.SetResult();
        await older;

        Expect.Equal((Searching, true), (page.SearchNote, page.HasSearchNote));

        newerGate.SetResult();
        await newer;

        Expect.Equal((string.Empty, false), (page.SearchNote, page.HasSearchNote));
    }

    [Fact]
    public async Task A_cancelled_search_ends_the_searching_note()
    {
        using var cancel = CancellationTokenSource.CreateLinkedTokenSource(Token);
        var api = ConceptPage.Serving(AConcepts.Three());
        var page = await ConceptPage.Shown(api);
        var (_, search) = Held(api, page, "Billing", cancel.Token);

        Expect.Equal(Searching, page.SearchNote);

        await cancel.CancelAsync();
        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => search);

        Expect.Equal((string.Empty, false), (page.SearchNote, page.HasSearchNote));
    }

    [Fact]
    public async Task A_search_that_throws_ends_the_searching_note()
    {
        var api = ConceptPage.Serving(AConcepts.Three());
        var page = await ConceptPage.Shown(api);
        var (gate, search) = Held(api, page, "Billing");

        Expect.Equal(Searching, page.SearchNote);

        gate.SetException(new InvalidOperationException("the read broke"));
        _ = await Assert.ThrowsAsync<InvalidOperationException>(() => search);

        Expect.Equal((string.Empty, false), (page.SearchNote, page.HasSearchNote));
    }

    [Fact]
    public async Task Clearing_during_a_search_ends_the_note_and_drops_the_late_answer()
    {
        var api = ConceptPage.Serving(AConcepts.Three());
        var page = await ConceptPage.Shown(api);
        var (gate, search) = Held(api, page, "Billing");
        Expect.Equal(Searching, page.SearchNote);

        page.ClearSearch();

        Expect.Equal((string.Empty, false), (page.SearchNote, page.HasSearchNote));

        gate.SetResult();
        await search;

        Expect.Equal(string.Empty, page.SearchNote);
        Expect.Sequence(["Self scheduling", "Billing", "Sync", "Other"], page.Concepts.Tiles.Select(t => t.Name));
    }

    [Fact]
    public async Task Switching_repo_during_a_search_ends_the_note_for_good()
    {
        var api = ConceptPage.Serving(AConcepts.Three());
        var page = await ConceptPage.Shown(api);
        var (gate, search) = Held(api, page, "Billing");
        Expect.Equal(Searching, page.SearchNote);

        await page.PickRepo("other-repo", Token);

        Expect.Equal((string.Empty, false), (page.SearchNote, page.HasSearchNote));

        gate.SetResult();
        await search;

        Expect.Equal((string.Empty, false), (page.SearchNote, page.Concepts.SearchActive));
    }

    // A search whose question the server has not answered yet: the gate lets the answer go.
    private static (TaskCompletionSource Gate, Task Search) Held(FakeSindriApi api, ContextPageViewModel page, string text, CancellationToken? cancellationToken = null)
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        api.QueryGate = gate;
        page.AnchorText = text;
        return (gate, page.Submit(cancellationToken ?? Token));
    }
}
