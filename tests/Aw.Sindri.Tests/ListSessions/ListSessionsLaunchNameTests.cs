using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Graph.Ids;
using Aw.Sindri.Core.Graph.Runs;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Core.Launch;
using Aw.Sindri.Core.Launches;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Features.GetSession;
using Aw.Sindri.Features.ListSessions;
using Aw.Sindri.Testing;
using Aw.Sindri.Tests.Views;

namespace Aw.Sindri.Tests.ListSessions;

/// <summary>A session a workflow started is named by its card, or by its workflow, not by its launch id (issue 6446).</summary>
public sealed class ListSessionsLaunchNameTests
{
    private const string Run = "board-build@1:7";
    private readonly SessionsRig _r = new();

    private ListSessionsService Service() => new(_r.Snapshot, _r.Catalog, _r.Checkouts, _r.Base.Callers, _r.Base.Clock,
        new LaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber(), _r.Files), new ListSessionsBoardScope(new ViewsHarness().Views));

    private GetSessionService Sheet() => new(_r.Snapshot, _r.Catalog, _r.Checkouts, _r.Base.Callers, new LaunchFacts(_r.LaunchViews, _r.Sandboxes, _r.Launches.Views, new PassThroughScrubber(), _r.Files));

    private Task Card(string title, string key) =>
        _r.Launches.Fold(EventTypes.BoardCardAdded, new BoardCardAdded(BoardCardId.From("crd_0123"), BoardId.From("brd-1"), "Todo", title, key, PrimaryPr: null));

    private async Task<string?> Title(string? own = null)
    {
        _ = _r.Publish([SessionsRig.Claude(), SessionsRig.Codex(), SessionsRig.Cursor() with { Title = own }]);
        using var human = _r.Human();
        var list = (await Service().Handle(new ListSessionsRequest(), SessionsRig.Token)).Value;
        return list.Sessions[2].Title;
    }

    private const string OnCard = """{"kind":"manual","payload":{"cardId":"crd_0123"}}""";

    private async Task NodeLaunch(string trigger)
    {
        await _r.Launches.Item(repo: null);
        await _r.Launches.Start(LaunchId.From(SessionsRig.Launch), run: Run, node: "build");
        await _r.Launches.Fold(EventTypes.WorkflowRunStarted,
            new WorkflowRunStartedPayload(WorkflowRunId.From(Run), WorkflowId.From("WF-00000000000000000000000000000001"), 1, trigger, "human", WorkflowRunMode.Live));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_direct_card_launch_uses_its_primary_pr_and_title_instead_of_the_worktree()
    {
        var card = BoardCardId.From("crd_0123");
        await _r.Launches.Fold(EventTypes.BoardCardAdded,
            new BoardCardAdded(card, BoardId.From("brd-1"), "Todo", "Fix the export", IssueKey: null, PrimaryPr: "acme/api#42"));
        await _r.Launches.Fold(EventTypes.BoardCardLinked,
            new BoardCardLinked(card, BoardCardLinkKind.Session, "cursor/snd-" + SessionsRig.Launch, From: null));

        Assert.Equal("PR #42 Fix the export", await Title(".claude/worktrees/sindri-open-" + SessionsRig.Launch));
        using var human = _r.Human();
        var sheet = (await Sheet().Handle(new GetSessionRequest(SessionsRig.Cursor().Ref), SessionsRig.Token)).Value;
        Assert.True(sheet.Session.BoardAgent);
        Assert.Equal("PR #42 Fix the export", sheet.Session.Title);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_on_a_card_names_the_session_by_the_cards_number_and_title()
    {
        await NodeLaunch(OnCard);
        await Card("Rate limit the export", "GH-4469");

        Assert.Equal("#4469 Rate limit the export", await Title());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_run_on_no_card_names_the_session_by_its_workflow()
    {
        await NodeLaunch("""{"kind":"manual"}""");

        Assert.Equal("workflow board-build", await Title());
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("#5430 Fix Healthy clip")]
    [InlineData("GH-5430: Fix Healthy clip")]
    public async Task A_card_title_that_starts_with_its_number_says_the_number_once(string title)
    {
        await NodeLaunch(OnCard);
        await Card(title, "GH-5430");

        Assert.Equal("#5430 Fix Healthy clip", await Title());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_long_card_title_is_cut_and_says_so()
    {
        await NodeLaunch(OnCard);
        await Card(new string('a', 200), "GH-7");

        var name = await Title();

        Assert.Equal((80, '\u2026'), (name!.Length, name[^1]));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_titled_with_its_launchs_session_name_is_named_by_the_run()
    {
        await NodeLaunch("""{"kind":"manual"}""");

        Assert.Equal("workflow board-build", await Title("✳ snd-" + SessionsRig.Launch));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task A_session_with_a_title_of_its_own_keeps_it()
    {
        await NodeLaunch("""{"kind":"manual"}""");

        Assert.Equal("Fix the export", await Title("Fix the export"));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task The_sessions_sheet_names_it_as_the_list_does()
    {
        await NodeLaunch("""{"kind":"manual"}""");
        _ = _r.Publish(SessionsRig.Three);
        using var human = _r.Human();

        var view = (await Sheet().Handle(new GetSessionRequest(new SessionRef(AgentId.From("cursor"), SessionId.From("pid-333-100"))), SessionsRig.Token)).Value;

        Assert.Equal("workflow board-build", view.Session.Title);
    }
}
