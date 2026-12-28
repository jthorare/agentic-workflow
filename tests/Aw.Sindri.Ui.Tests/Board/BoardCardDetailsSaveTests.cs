using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The card's own fields are sent to Sindri (issue 5808).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardDetailsSaveTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7480");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact]
    public async Task Closing_the_card_sends_what_was_typed_and_only_that()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);

        card.Notes = "already scoped";
        card.Priority = "High";
        hub.CloseDetail();

        var sent = Assert.Single(_server.DetailSaves);
        Assert.Equal((card.Id, "already scoped", "High", null, null), (sent.Card, sent.Notes, sent.Priority, sent.Due, sent.Labels));
    }

    [Fact]
    public async Task Quitting_with_the_card_open_sends_what_was_typed()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);
        card.DueText = "2026-12-24";

        await hub.SaveOpenCard();

        Assert.Equal("2026-12-24", Assert.Single(_server.DetailSaves).Due);
    }

    [Fact]
    public async Task Notes_say_when_they_are_not_saved_and_when_they_are()
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);

        card.Notes = "already scoped";
        Assert.Equal((true, "Not saved yet"), (card.HasUnsavedNotes, card.NotesStateText));

        await hub.SaveDetails(card, Token);
        Assert.Equal((false, "Saved"), (card.HasUnsavedNotes, card.NotesStateText));
    }

    [Fact]
    public async Task Notes_stay_not_saved_when_saving_fails()
    {
        _server.SeedBoards(BoardSamples.Typical);
        _server.DetailsError = new Error("SND-BOARD-001", ErrorKind.Conflict, "busy");
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);

        card.Notes = "already scoped";
        await hub.SaveDetails(card, Token);

        Assert.Equal((true, "Not saved yet"), (card.HasUnsavedNotes, card.NotesStateText));
    }
}
