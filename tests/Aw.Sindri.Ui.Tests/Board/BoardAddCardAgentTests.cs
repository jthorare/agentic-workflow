using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The list of agents under "Add and start" (issue 7014): what it offers, and what the start of the new card sends.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardAddCardAgentTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private async Task<(BoardHubViewModel Hub, BoardColumnViewModel Column)> Form(string? claudeMissing = null, bool served = true)
    {
        if (served)
        {
            _server.BoardAgents = new BoardAgentsView(
                [new("antigravity", "Antigravity", Missing: "not installed"), new("claude-code", "Claude Code", Picked: true, Missing: claudeMissing), new("codex", "Codex")]);
        }

        _server.SeedBoards(new ComposedBoardView(new BoardRowView("brd_1", "Trailhead", ["To Do", "In Progress", "Done"], "acme/app"), [], [], LeftBehind: 0, BoardSamples.Github));
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var column = hub.Columns[0];
        await hub.BeginAddCard(column, Token);
        column.NewCardTitle = "Plan the route";
        return (hub, column);
    }

    private static void Pick(BoardColumnViewModel column, string agent) =>
        column.AddAgent = column.AddAgents.Single(a => string.Equals(a.Id, agent, StringComparison.Ordinal));

    [Fact]
    public async Task The_form_lists_the_boards_agents_with_the_plain_one_shown()
    {
        var (hub, column) = await Form();
        using var owned = hub;

        Assert.True(column.IsAddingCard);
        Assert.Equal(
            [new RailAgentChoice("antigravity", "Antigravity (not installed)", Enabled: false), new RailAgentChoice("claude-code", "Claude Code", Enabled: true), new RailAgentChoice("codex", "Codex", Enabled: true)],
            column.AddAgents);
        Assert.Equal(("claude-code", string.Empty), (column.AddAgent?.Id, column.AddAgentNote));
    }

    [Fact]
    public async Task Add_and_start_sends_the_picked_agent_and_the_next_form_starts_over()
    {
        var (hub, column) = await Form();
        using var owned = hub;

        Pick(column, "codex");
        Assert.Contains("only in its terminal", column.AddAgentNote, StringComparison.Ordinal);
        await hub.AddAndStartCard(column, Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Equal(("codex", 0L), (sent.Provider, sent.ExpectSeat));
        Assert.Equal("claude-code", column.AddAgent?.Id);
    }

    [Fact]
    public async Task Add_and_start_without_a_choice_names_no_agent()
    {
        var (hub, column) = await Form();
        using var owned = hub;

        column.AddAgent = column.AddAgent;   // the list writes back the line it was given
        await hub.AddAndStartCard(column, Token);

        var sent = Assert.Single(_server.Woken);
        Assert.Null(sent.Provider);
        Assert.Null(sent.ExpectSeat);
    }

    [Fact]
    public async Task An_agent_that_cannot_start_is_not_taken()
    {
        var (hub, column) = await Form();
        using var owned = hub;

        Pick(column, "antigravity");
        await hub.AddAndStartCard(column, Token);

        Assert.Null(Assert.Single(_server.Woken).Provider);
    }

    [Fact]
    public async Task The_form_says_when_the_plain_agent_cannot_start()
    {
        var (hub, column) = await Form(claudeMissing: "not signed in");
        using var owned = hub;

        Assert.Equal("Claude Code (not signed in)", column.AddAgent?.Label);
        Assert.Contains("Start can't start", column.AddAgentNote, StringComparison.Ordinal);
    }

    // a start can be refused, for one because the card needs a repository: the card's own list shows the pick, and Start there sends it
    [Fact]
    public async Task The_opened_card_keeps_the_agent_picked_in_the_form()
    {
        var (hub, column) = await Form();
        using var owned = hub;
        _server.CardReplies = FakeSindriApi.NoAgentRead with
        {
            Agent = new CardAgentSeatView(Occupant: "none", State: "none", Route: "wake", Choices: [new("claude-code", "Claude Code", Picked: true), new("codex", "Codex")]),
        };

        Pick(column, "codex");
        await hub.AddAndStartCard(column, Token);
        await hub.LoadReplies(Token);

        Assert.Equal("codex", hub.RailAgent?.Id);
    }

    [Fact]
    public async Task A_new_read_of_the_agents_keeps_the_pick()
    {
        var (hub, column) = await Form();
        using var owned = hub;

        Pick(column, "codex");
        await hub.Refresh(_url, Token);
        await hub.BeginAddCard(column, Token);   // the form's own read of the list, again

        Assert.Equal("codex", column.AddAgent?.Id);
        await hub.AddAndStartCard(column, Token);
        Assert.Equal("codex", Assert.Single(_server.Woken).Provider);
    }

    [Fact]
    public async Task A_card_added_without_a_start_keeps_the_picked_agent()
    {
        var (hub, column) = await Form();
        using var owned = hub;

        Pick(column, "codex");
        await hub.SubmitAddCard(column, Token);

        var saved = Assert.Single(_server.DetailSaves);
        Assert.Equal(("codex", null), (saved.Agent, saved.Notes));
        Assert.Empty(_server.Woken);
        Assert.Equal((false, string.Empty), (column.IsAddingCard, column.AddProblem));
    }

    [Fact]
    public async Task A_card_added_without_a_start_or_a_choice_saves_no_agent()
    {
        var (hub, column) = await Form();
        using var owned = hub;

        await hub.SubmitAddCard(column, Token);

        Assert.Empty(_server.DetailSaves);
    }

    // an issue's card may have an agent of another kind already
    [Fact]
    public async Task The_column_says_when_the_added_card_could_not_keep_the_agent()
    {
        var (hub, column) = await Form();
        using var owned = hub;
        _server.DetailsError = new Error("SND-CLI-003", ErrorKind.Invalid, "the card already has an agent");

        Pick(column, "codex");
        await hub.SubmitAddCard(column, Token);

        Assert.False(column.IsAddingCard);
        Assert.StartsWith("The card is added. Couldn't keep its agent.", column.AddProblem, StringComparison.Ordinal);
    }

    [Fact]
    public async Task A_server_without_the_list_leaves_the_form_as_it_was()
    {
        var (hub, column) = await Form(served: false);
        using var owned = hub;

        Assert.False(column.ShowAddAgent);
        Assert.Contains("Starts Claude Code", column.AddAndStartTip, StringComparison.Ordinal);
        await hub.AddAndStartCard(column, Token);

        Assert.Null(Assert.Single(_server.Woken).Provider);
    }
}
