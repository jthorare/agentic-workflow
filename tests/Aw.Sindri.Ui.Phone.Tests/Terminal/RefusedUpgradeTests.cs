using System.Net;
using System.Text;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Terminal;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Terminal;

/// <summary>A terminal's dial that is refused with 503 gives no code, so the computer is asked which it was.</summary>
[Trait("Lane", "unit")]
public sealed class RefusedUpgradeTests : IDisposable
{
    private const string Ready = "GET /app/ready";
    private const string Off = """{"title":"SND-REMOTE-004","status":503}""";
    private const string Unreadable = """{"title":"SND-REMOTE-009","status":503}""";

    private readonly CannedSindri _sindri = new();
    private readonly FakeTerminals _terminals = new();
    private readonly HttpClient _http;

    public RefusedUpgradeTests()
    {
        _http = new HttpClient(_sindri);
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }

    [Theory]
    [InlineData(Unreadable, HttpStatusCode.ServiceUnavailable)]
    [InlineData("""{"service":"sindri-remote"}""", HttpStatusCode.OK)]
    [InlineData("starting", HttpStatusCode.ServiceUnavailable)]
    [InlineData(null, HttpStatusCode.OK)]
    public async Task A_sindri_that_is_not_ready_yet_is_asked_again(string? body, HttpStatusCode status)
    {
        if (body is not null)
        {
            _sindri.On(Ready, body, status);
        }

        Assert.Equal(4017, await CloseCode(refused: 4503));
        Assert.Equal([Ready], _sindri.Calls, StringComparer.Ordinal);
    }

    [Fact]
    public async Task Remote_access_that_is_off_ends_the_view()
    {
        _sindri.On(Ready, Off, HttpStatusCode.ServiceUnavailable);

        Assert.Equal(4503, await CloseCode(refused: 4503));
    }

    [Theory]
    [InlineData(4401)]
    [InlineData(4016)]
    [InlineData(null)]
    public async Task Nothing_is_asked_after_another_answer(int? code)
    {
        Assert.Equal(code, await CloseCode(refused: code));
        Assert.Empty(_sindri.Calls);
    }

    [Fact]
    public async Task The_phones_own_terminals_ask_after_a_503()
    {
        var (listener, api) = Loopback.Listen();
        using var closing = listener;
        var connector = RemoteSindri.Terminals(new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value);

        var connecting = connector.Connect(new TerminalOpen(api, "claude-code", "s1", 80, 24), Token);
        var upgrade = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10), Token);
        upgrade.Response.StatusCode = 503;
        upgrade.Response.Close();
        var ask = await listener.GetContextAsync().WaitAsync(TimeSpan.FromSeconds(10), Token);
        ask.Response.StatusCode = 503;
        ask.Response.Close(Encoding.UTF8.GetBytes(Unreadable), willBlock: false);
        await using var link = await connecting;

        Assert.Equal("/app/ready", ask.Request.Url!.AbsolutePath);
        Assert.Equal(4017, link!.CloseCode);
    }

    private async Task<int?> CloseCode(int? refused)
    {
        _ = _terminals.Add(refused);
        var connector = new RefusedTerminals(_terminals, _http, new FakeTimeProvider());
        await using var link = await connector.Connect(new TerminalOpen(RemoteSindri.Address(5000), "claude-code", "s1", 80, 24), Token);
        return link!.CloseCode;
    }
}
