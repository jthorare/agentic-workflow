using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>A card in its column says Ended and offers Resume from the board's read, before anybody opens it.</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardEndedReadTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7410/");

    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static BoardCardView Quiet => BoardSamples.Card("crd_1", "In Progress", "Plan the route");

    private static BoardCardView Ended => Quiet with { AgentEnded = true };

    private void Serve(BoardCardView card) => _server.SeedBoards(BoardSamples.Board([card], [], leftBehind: 0, BoardSamples.Github));

    private async Task<(BoardHubViewModel Hub, BoardCardViewModel Card)> Shown(BoardCardView first)
    {
        Serve(first);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        return (hub, hub.Columns.SelectMany(static c => c.Cards).Single());
    }

    private async Task Read(BoardHubViewModel hub, BoardCardView card)
    {
        Serve(card);
        await hub.Refresh(_url, Token);
    }

    private static (bool Ended, string? Action) Says(BoardCardViewModel card) =>
        (string.Equals(card.StatusWord, Labels.BoardSessionEnded, StringComparison.Ordinal), card.PrimaryQuickActionLabel);

    [Fact]
    public async Task A_card_nobody_opened_says_ended_and_offers_resume()
    {
        var (hub, card) = await Shown(Ended);
        using var owned = hub;

        Assert.Equal((true, Labels.RailResume), Says(card));
    }

    [Fact]
    public async Task An_agent_a_person_stopped_reads_as_stopped_by_you_and_offers_resume()
    {
        var (hub, card) = await Shown(Ended);
        using var owned = hub;
        List<string?> changed = [];
        card.PropertyChanged += (_, e) => changed.Add(e.PropertyName);

        await Read(hub, Ended with { AgentStopped = true });

        Assert.Equal(("Stopped by you", "Stopped by you", Labels.RailResume), (card.StatusWord, card.DetailAgentStatus, card.PrimaryQuickActionLabel));
        Assert.Contains(nameof(card.StatusWord), changed, StringComparer.Ordinal);
    }

    private static readonly CardSeatRefusalView _held = new("SND-WAKE-008", "An earlier message to this card may not have arrived.", "Look at the agent's terminal, then release it: sindri board card reply crd_1 --release 1111");

    private const string HeldLine = "An earlier message to this card may not have arrived. Open the card to see what to do.";

    [Fact]
    public async Task A_card_whose_resume_is_refused_offers_none_and_says_why()
    {
        var (hub, card) = await Shown(Ended with { ResumeRefusal = _held });
        using var owned = hub;

        Assert.Equal((true, string.Empty, HeldLine), (Says(card).Ended, Says(card).Action, card.ResumeRefusedText));

        Assert.DoesNotContain("sindri board card", card.ResumeRefusedText, StringComparison.Ordinal);
        Assert.Equal("More", card.ColumnMenuText);

        await Read(hub, Ended);

        Assert.Equal("▾", card.ColumnMenuText);
        Assert.Equal((true, Labels.RailResume, string.Empty), (Says(card).Ended, Says(card).Action, card.ResumeRefusedText));
    }

    [Fact]
    public async Task What_the_opened_card_refuses_its_column_refuses_too()
    {
        var (hub, card) = await Shown(Ended);
        using var owned = hub;
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(State: "ended", Route: "none", Resumable: true, Refusal: _held) };

        hub.SelectCard(card);
        await hub.LoadReplies(Token);

        Assert.Equal((string.Empty, HeldLine), (card.PrimaryQuickActionLabel, card.ResumeRefusedText));
    }

    [Fact]
    public async Task A_read_without_the_field_means_unknown_and_changes_nothing()
    {
        var (hub, card) = await Shown(Quiet);
        using var owned = hub;
        var older = Says(card);
        Assert.Equal((false, Labels.RailStart), older);

        await Read(hub, Ended);
        await Read(hub, Quiet with { Card = Quiet.Card with { Title = "Plan the route again" } });

        Assert.Equal((true, Labels.RailResume), Says(card));
    }

    [Fact]
    public async Task A_resumed_agent_takes_the_word_away()
    {
        var (hub, card) = await Shown(Ended);
        using var owned = hub;

        await Read(hub, BoardSamples.Card("crd_1", "In Progress", "Plan the route", sessions: 1));

        Assert.False(card.AgentEnded);
    }

    [Fact]
    public async Task The_open_cards_own_read_wins_over_the_boards()
    {
        var (hub, card) = await Shown(Quiet);
        using var owned = hub;
        _server.CardReplies = FakeSindriApi.NoAgentRead with { Agent = new CardAgentSeatView(State: "working") };
        hub.SelectCard(card);
        await hub.LoadReplies(Token);
        // the read of the open card that follows the board's has not answered yet
        _server.ReadReplies = static _ => new TaskCompletionSource<Result<CardReplyDetailView>>().Task;

        await Read(hub, Ended);

        Assert.False(card.AgentEnded);
    }
}
