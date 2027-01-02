using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Testing;
using Aw.Sindri.Ui.ViewModels;
using Aw.Sindri.Ui.ViewModels.Board;

namespace Aw.Sindri.Ui.Tests.Board;

/// <summary>The open card says what Sindri found when it ran the card's check on both commits (issue 7049).</summary>
[Lane(TestLane.Unit)]
public sealed class BoardCardProofTests
{
    private static readonly Uri _url = new("http://127.0.0.1:7480");
    private readonly FakeSindriApi _server = new();

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Theory]
    [InlineData("fixed", "current", "proven", "Fixed", "", true)]
    [InlineData("fixed", "commit-changed", "stale", "Fixed", "Out of date: the card has a newer commit", false)]
    [InlineData("fixed", "check-changed", "stale", "Fixed", "Out of date: the check was changed", false)]
    [InlineData("comes-and-goes", "current", "inconclusive", "Comes and goes", "", false)]
    [InlineData("cant-tell", "current", "inconclusive", "Can't tell", "", false)]
    [InlineData("a-newer-word", "current", "inconclusive", "Can't tell", "", false)]
    public async Task Only_a_current_fixed_is_drawn_as_fixed(string verdict, string age, string status, string title, string stale, bool green)
    {
        _server.CardProof = new CardProofView("d", BoardProofSamples.Proof(verdict), age) { Status = status };

        var card = await Opened();

        Assert.Equal((title, "why", stale, green), (card.Proof.Title, card.Proof.Reason, card.Proof.Stale, card.Proof.IsFixed));
    }

    [Fact]
    public void An_older_servers_proof_without_outcomes_is_read_as_one_without_any()
    {
        var json = """{"checkHash":"d","check":[],"proof":{"oldCommit":"a","newCommit":"b","at":"2026-01-01T00:00:00Z","verdict":"fixed","reason":"why","pictures":[],"steps":[]},"age":"current","status":"proven"}"""u8;
        var read = AwJson.Deserialize<CardProofView>(json.ToArray(), SindriApiClient.Json).Value;

        Assert.Equal(("Fixed", false), (BoardCardProof.Of(read).Title, BoardCardProof.Of(read).HasOutcomes));
    }

    [Fact]
    public async Task A_read_failure_clears_the_last_green_verdict()
    {
        _server.CardProof = new CardProofView("d", BoardProofSamples.Proof("fixed"), "current") { Status = "proven" };
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var card = await Opened(hub);
        Assert.True(card.Proof.IsFixed);

        _server.CardProof = new Error("SND-PROOF-001", ErrorKind.Invalid, "The check changed");
        await hub.LoadProof(Token);

        Assert.False(card.Proof.IsFixed);
    }

    [Fact]
    public async Task A_card_without_a_check_shows_nothing_and_one_whose_check_never_ran_says_so()
    {
        Assert.False((await Opened()).Proof.IsShown);

        _server.CardProof = new CardProofView("d");

        Assert.Equal("No verdict yet", (await Opened()).Proof.Title);
    }

    [Fact]
    public async Task The_card_says_what_was_checked_and_how_often()
    {
        _server.CardProof = new CardProofView("d", BoardProofSamples.Proof("fixed") with { OldNamedBy = "session:cli" }, "current") { Tally = new ProofTallyView(5, 3, 1, 1) };

        var proof = (await Opened()).Proof;

        Assert.Equal(2, proof.Steps.Count);
        Assert.Equal("Checked 5 times. Another verdict 3 times, once on these two commits. No verdict once.", proof.Tally);
        Assert.Equal("The old commit was named by hand by an agent (session:cli)", proof.OldNamed);
    }

    [Fact]
    public async Task Both_pictures_show_and_are_read_once_per_proof()
    {
        _server.CardProof = new CardProofView("d", BoardProofSamples.Proof("fixed"), "current") { Status = "proven" };
        (_server.ProofPictures["old"], _server.ProofPictures["new"]) = ("AQ==", "Ag==");
        var hub = new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        var card = await Opened(hub);

        await hub.LoadProof(Token);

        Assert.Equal([1], card.Proof.Before!.Value.ToArray());
        Assert.Equal([2], card.Proof.After!.Value.ToArray());
        Assert.Equal(2, _server.ProofPictureCalls);
    }

    private async Task<BoardCardViewModel> Opened(BoardHubViewModel? given = null)
    {
        _server.SeedBoards(BoardSamples.Typical);
        var hub = given ?? new BoardHubViewModel(_server, new Preferences(new InMemoryPreferencesStore()), new FakeLauncher());
        await hub.Refresh(_url, Token);
        var card = hub.Columns.SelectMany(static c => c.All).First(static c => c.Id.StartsWith("crd_", StringComparison.Ordinal));
        hub.SelectCard(card);
        return card;
    }
}
