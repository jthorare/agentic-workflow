using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A re-read updates the cards whose own answer changed and leaves every other card alone (issue 5997).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardHubChangedCardTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<BoardHubViewModel> Shown()
    {
        _server.SeedBoards(BoardSamples.Typical);
        _server.SeedBoardBindings("brd_1", Binding(revision: 1));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        return hub;
    }

    private static BoardBindingRowView Binding(long revision, string workflow = "bug-to-pr") =>
        new("bnd_1", "brd_1", "In Progress", "enter", ActionName: null, Filter: null, workflow, WorkflowRevision: 1, "hash", Repo: null, new Dictionary<string, string>(StringComparer.Ordinal), OutcomeDestination: null, Paused: false, Disabled: false, revision, BoardSamples.Noon);

    private static ComposedBoardView WithFirstCardTitled(string title) =>
        BoardSamples.Typical with { Cards = [BoardSamples.Card("crd_1", "In Progress", title, BoardSamples.Pr(40, title, ci: "running"), sessions: 1), BoardSamples.Typical.Cards![1]] };

    private static BoardCardViewModel Card(BoardHubViewModel hub, string id) => hub.Columns.SelectMany(static c => c.Cards).Single(c => string.Equals(c.Id, id, StringComparison.Ordinal));

    [Fact]
    public async Task Only_the_card_that_changed_raises_changes()
    {
        var hub = await Shown();
        var raised = new List<string>();
        foreach (var card in hub.Columns.SelectMany(static c => c.Cards))
        {
            card.PropertyChanged += (_, _) => raised.Add(card.Id);
        }

        _server.SeedBoards(WithFirstCardTitled("Rate limit the import"));
        await hub.Refresh(_url, Token);

        Assert.Equal(["crd_1"], raised.Distinct(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal("Rate limit the import", Card(hub, "crd_1").Title);
    }

    [Fact]
    public async Task The_bindings_list_keeps_its_rows_until_a_binding_changes()
    {
        var hub = await Shown();
        var row = hub.Bindings.Single();

        _server.SeedBoardBindings("brd_1", Binding(revision: 1));   // the same binding in a new answer
        await hub.Refresh(_url, Token);
        var same = hub.Bindings.Single();
        _server.SeedBoardBindings("brd_1", Binding(revision: 2, workflow: "review"));
        await hub.Refresh(_url, Token);

        Assert.Same(row, same);
        Assert.Equal("review", hub.Bindings.Single().Workflow);
    }

    [Fact]
    public async Task A_PR_card_whose_session_was_replaced_by_another_shows_the_new_session()
    {
        var hub = await Shown();
        var prOnly = BoardSamples.Typical.PrOnly!;

        _server.SeedBoards(BoardSamples.Typical with { PrOnly = [prOnly[0] with { Sessions = ["ses_2"] }, .. prOnly.Skip(1)] });
        await hub.Refresh(_url, Token);

        Assert.Equal("ses_2", Card(hub, "acme/app#42").PrimarySessionId);
    }

    [Fact]
    public async Task A_card_moved_only_in_the_app_goes_back_when_another_card_changes()
    {
        var hub = await Shown();
        var moved = Card(hub, "crd_2");
        moved.ApplyColumn("Done");
        moved.ApplyHandsOff(on: false);

        _server.SeedBoards(WithFirstCardTitled("Rate limit the import"));
        await hub.Refresh(_url, Token);

        Assert.Equal(("Backlog", true), (moved.Column, moved.IsHandsOff));
    }

    [Fact]
    public async Task Two_cards_of_one_issue_each_name_the_other()
    {
        var hub = await Shown();

        _server.SeedBoards(BoardSamples.Board([BoardSamples.Card("crd_1", "Backlog", "My plan", issue: "ENG-1", ofIssue: true), BoardSamples.Card("crd_2", "Done", "Build checkout", issue: "ENG-1", ofIssue: true), BoardSamples.Card("crd_3", "Done", "Review it", issue: "ENG-1")], [], 0, BoardSamples.Github));
        await hub.Refresh(_url, Token);

        Assert.Equal("Same issue as \"Build checkout\" in Done", Card(hub, "crd_1").TwinNote);
        Assert.Equal("Same issue as \"My plan\" in Backlog", Card(hub, "crd_2").TwinNote);
        Assert.Empty(Card(hub, "crd_3").TwinNote);
    }

    [Fact]
    public async Task A_note_saved_elsewhere_shows_on_the_card()
    {
        var hub = await Shown();
        var card = BoardSamples.Typical.Cards![1];

        _server.SeedBoards(BoardSamples.Typical with { Cards = [BoardSamples.Typical.Cards[0], card with { Card = card.Card with { Notes = "Ask first" } }] });
        await hub.Refresh(_url, Token);

        Assert.Equal("Ask first", Card(hub, "crd_2").Notes);
    }
}
