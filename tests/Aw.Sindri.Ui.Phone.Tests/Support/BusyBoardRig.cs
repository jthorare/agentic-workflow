using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Support;

/// <summary>The Boards tab over the busy sample board, with an owner check the test answers.</summary>
internal sealed class BusyBoardRig : IDisposable
{
    internal const string Board = "GET /sindri/boards/brd_1";
    internal const string Rules = "GET /sindri/boards/brd_1/bindings";
    internal const string MergeRead = "GET /sindri/board-cards/card_1/merge";
    internal const string MergeWrite = "POST /sindri/board-cards/merge";

    private readonly HttpClient _http;

    internal BusyBoardRig()
    {
        _http = new HttpClient(Sindri);
        foreach (var path in (string[])["/sindri/boards", "/sindri/boards/brd_1", "/sindri/boards/brd_1/bindings", "/sindri/board-cards/card_1/merge", "/sindri/board-cards/card_1/proof", "/sindri/board-cards/card_1/proof/old", "/sindri/board-cards/card_1/proof/new"])
        {
            Sindri.On("GET " + path, Said(path));
        }

        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch));
        Owner.Name = "Touch ID";
        Tab = new BoardsViewModel(
            api,
            static () => RemoteSindri.Address(5000),
            new BoardDoors(static (_, _) => { }, new NeedsYouDoor())
            {
                Gate = new BiometricGate(Owner),
                Review = (repo, number) => Reviewed.Add((repo, number)),
                CanReview = static () => true,
                Mate = Asked.Add,
            },
            new FakeTimeProvider(KnownInstants.Epoch));
    }

    internal CannedSindri Sindri { get; } = new();

    internal FakeAppLock Owner { get; } = new();

    internal BoardsViewModel Tab { get; }

    internal List<(string Repo, int Number)> Reviewed { get; } = [];

    internal List<MatePromptContext> Asked { get; } = [];

    internal IEnumerable<string> Writes => Sindri.Calls.Where(static c => c.StartsWith("POST", StringComparison.Ordinal));

    public void Dispose() => _http.Dispose();

    internal static string Said(string path) => BusyBoard.Answer(path, "all") ?? string.Empty;

    internal async Task<PhoneBoardCard> Card(string id = "card_1")
    {
        await Tab.Load();
        return Tab.Cards.Single(c => string.Equals(c.Id, id, StringComparison.Ordinal));
    }

    internal async Task<T> Open<T>(PhoneCommand tap)
        where T : BoardSheet
    {
        await tap.Run();
        var sheet = Assert.IsType<T>(Tab.Sheet);
        await Tab.SheetRead;
        return sheet;
    }

    internal void Refuse(string route, string detail, HttpStatusCode status = HttpStatusCode.Conflict) =>
        Sindri.On(route, $$"""{"type":"about:blank","title":"SND-CARD-409","status":{{((int)status).ToString(System.Globalization.CultureInfo.InvariantCulture)}},"detail":"{{detail}}"}""", status);
}
