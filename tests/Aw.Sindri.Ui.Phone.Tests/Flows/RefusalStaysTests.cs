using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

#pragma warning disable MA0136 // why: the raw strings are JSON, where a line end changes nothing

namespace Aw.Sindri.Ui.Phone.Tests.Flows;

/// <summary>Why an answer or a move didn't count stays on the screen until the person taps again or closes it.</summary>
[Trait("Lane", "unit")]
public sealed class RefusalStaysTests : IDisposable
{
    private const string Why = "This was answered already.";
    private const string Refusal = $$"""{"title":"SND-TEST-001","detail":"{{Why}}"}""";
    private const string Row = """{"id":"brd_1","name":"Sprint","columns":["To Do","In Progress"],"autoMove":false}""";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;

    public RefusalStaysTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
    }

    public void Dispose() => _http.Dispose();

    [Fact]
    public async Task A_refused_answer_is_said_until_it_is_closed()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        _sindri.On(Waits.Answer("DEC-1"), Refusal, HttpStatusCode.Conflict);
        var tab = NeedsYou();
        await tab.Load();

        await tab.Cards[0].Choices[0].Send.Run();
        await tab.Load();
        Assert.Equal((Why, null), (tab.Refused.Text, tab.Problem));

        await tab.Refused.Close.Run();
        Assert.Null(tab.Refused.Text);
    }

    [Fact]
    public async Task The_next_answer_takes_the_old_reason_away()
    {
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        _sindri.On(Waits.Answer("DEC-1"), Refusal, HttpStatusCode.Conflict);
        var tab = NeedsYou();
        await tab.Load();
        await tab.Cards[0].Choices[0].Send.Run();
        Assert.Equal(Why, tab.Refused.Text);
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        _clock.Advance(SteadyCards.Settles);

        await tab.Cards[0].Choices[0].Send.Run();

        Assert.Null(tab.Refused.Text);
    }

    [Fact]
    public async Task A_refused_move_is_said_until_it_is_closed()
    {
        _sindri.On("GET /sindri/boards", $$"""{"boards":[{{Row}}]}""");
        _sindri.On("GET /sindri/boards/brd_1", $$$"""{"boards":null,"board":{"board":{{{Row}}},"cards":[{"card":{"id":"card_1","column":"In Progress","title":"Fix the thing","version":3}}],"prOnly":[],"leftBehind":0}}""");
        var tab = new BoardsViewModel(_api, static () => RemoteSindri.Address(5000));
        await tab.Load();

        await tab.Cards[0].Moves[0].Open.Run();
        var why = tab.Refused.Text;
        await tab.Load();

        Assert.NotNull(why);
        Assert.Equal((why, null), (tab.Refused.Text, tab.Problem));
        await tab.Refused.Close.Run();
        Assert.Null(tab.Refused.Text);
    }

    private NeedsYouViewModel NeedsYou() => new(_api, static () => RemoteSindri.Address(5000), new FakeAppLock(), _clock);
}
