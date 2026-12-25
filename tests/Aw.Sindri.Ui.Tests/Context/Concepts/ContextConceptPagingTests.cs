using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Context;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels.Context;

namespace Aw.Sindri.Ui.Tests.Context.Concepts;

/// <summary>Issue 6744: the first page of the concepts is drawn when it arrives and the later ones are added behind it.</summary>
[Lane(TestLane.Unit)]
public sealed class ContextConceptPagingTests
{
    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static ContextConceptsView First { get; } = AConcepts.Ok([AConcepts.Concept("concept:billing", "Billing")], next: "c2");

    private static ContextConceptsView Second { get; } = AConcepts.Ok([AConcepts.Concept("concept:sync", "Sync")]);

    private static RouteAnswer Broken => new(HttpStatusCode.InternalServerError, "{}");

    // A server whose first page answers at once and whose later reads wait for the gate.
    private static FakeSindriApi Held(TaskCompletionSource gate)
    {
        var api = new FakeSindriApi();
        api.ContextConceptsAnswer = query =>
        {
            api.ContextConceptsGate = query.Cursor is null ? gate : null;
            return AConcepts.Served(query.Cursor is null ? First : Second);
        };
        return api;
    }

    private static async Task Asked(FakeSindriApi api, int reads)
    {
        while (api.ContextConceptsAsked.Count < reads)
        {
            await Task.Yield();
        }
    }

    private static IEnumerable<string> Names(ContextPageViewModel page) => page.Concepts.Tiles.Select(static t => t.Name);

    [Fact]
    public async Task The_first_page_is_drawn_while_the_second_is_read_and_its_rows_stay_the_same_ones()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = Held(gate);
        var page = await ConceptPage.Made(api);

        var opening = page.Opened(Token);
        await Asked(api, 2);
        var drawn = page.Concepts.Tiles[0];
        Expect.Sequence(["Billing"], Names(page));
        Expect.Equal((true, false), (page.Concepts.HasPagingText, page.Concepts.CanRetryPaging));

        gate.SetResult();
        await opening;

        Expect.Sequence(["Billing", "Sync"], Names(page));
        Expect.True(ReferenceEquals(drawn, page.Concepts.Tiles[0]));
        Expect.True(!page.Concepts.HasPagingText);
    }

    [Fact]
    public async Task A_later_page_that_fails_keeps_the_cards_and_retry_reads_it_again()
    {
        var broken = true;
        var api = new FakeSindriApi { ContextConceptsAnswer = query => query.Cursor is null ? AConcepts.Served(First) : broken ? Broken : AConcepts.Served(Second) };

        var page = await ConceptPage.Shown(api);

        Expect.Sequence(["Billing"], Names(page));
        Expect.True(page.Concepts.CanRetryPaging);

        broken = false;
        page.Concepts.RetryPaging?.Invoke();

        Expect.Sequence(["Billing", "Sync"], Names(page));
        Expect.True(!page.Concepts.HasPagingText);
        Expect.Sequence([null, "c2", "c2"], api.ContextConceptsAsked.Select(static q => q.Cursor));
    }

    [Fact]
    public async Task Leaving_the_page_stops_the_read_and_coming_back_goes_on_from_the_missing_page()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = Held(gate);
        var page = await ConceptPage.Made(api);
        var opening = page.Opened(Token);
        await Asked(api, 2);

        page.Left();
        await opening;

        Expect.Sequence(["Billing"], Names(page));

        gate.SetResult();
        await page.Opened(Token);

        Expect.Sequence(["Billing", "Sync"], Names(page));
        Expect.Sequence([null, "c2", "c2"], api.ContextConceptsAsked.Select(static q => q.Cursor));
    }

    [Fact]
    public async Task A_concept_opened_while_pages_are_read_stays_open()
    {
        var gate = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var api = Held(gate);
        var page = await ConceptPage.Made(api);
        var opening = page.Opened(Token);
        await Asked(api, 2);

        await page.OpenConcept("concept:billing", Token);
        gate.SetResult();
        await opening;

        Expect.Equal(("concept:billing", 2), (page.OpenedConceptId, page.Concepts.Tiles.Count));
    }
}
