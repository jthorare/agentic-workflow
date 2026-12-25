using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ListSessions;

/// <summary>A session a workflow started is named by its card, or by its workflow, not by its launch id (issue 6446).</summary>
public sealed class ListSessionsLaunchNameTests
{
    private const string Run = "board-build@1:7";
    private readonly SessionsRig _r = new();

    private ListSessionsService Service() => new(_r.Snapshot, _r.Catalog, _r.Base.Profiles, _r.Base.Callers, _r.Base.Clock,
        new ListSessionsLaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber()), new ListSessionsBoardScope(new ViewsHarness().Views));

    private async Task<string?> Title()
    {
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();
        var list = (await Service().Handle(new ListSessionsRequest(), SessionsRig.Token)).Value;
        return list.Sessions[2].Title;
    }

    private async Task NodeLaunch(string trigger)
    {
        await _r.Launches.Item(repo: null);
        await _r.Launches.Start(LaunchId.From(SessionsRig.Launch), run: Run, node: "build");
        await _r.Launches.Fold(EventTypes.WorkflowRunStarted,
            new WorkflowRunStartedPayload(WorkflowRunId.From(Run), WorkflowId.From("WF-00000000000000000000000000000001"), 1, trigger, "human", WorkflowRunMode.Live));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_on_a_card_names_the_session_by_the_cards_number_and_title()
    {
        await NodeLaunch("""{"kind":"manual","payload":{"cardId":"crd_0123"}}""");
        await _r.Launches.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd_0123"), BoardId.From("brd-1"), "Todo", "Rate limit the export", "GH-4469", PrimaryPr: null));

        Assert.Equal("#4469 Rate limit the export", await Title());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_on_no_card_names_the_session_by_its_workflow()
    {
        await NodeLaunch("""{"kind":"manual"}""");

        Assert.Equal("workflow board-build", await Title());
    }
}
