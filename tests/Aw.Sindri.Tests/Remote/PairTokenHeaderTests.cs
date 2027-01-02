using Aw.Sindri.Client;
using Aw.Sindri.Contracts.Routes;
using Aw.Sindri.Core.Ids;
using Aw.Sindri.Testing;

namespace Aw.Sindri.Tests.Remote;

/// <summary>A session's CLI sends the per-start token with three calls only, the mint of a pair code, 'remote on' and 'remote status', and only to this machine; it still calls as a session.</summary>
public sealed class PairTokenHeaderTests
{
    private const string Mint = "http://127.0.0.1:7480/sindri/remote/pair-codes";

    [Theory, Trait("Lane", "unit")]
    [InlineData(Mint, false, true)]
    [InlineData(Mint, true, true)]
    [InlineData("http://127.0.0.1:7480/sindri/remote/on", false, true)]
    [InlineData("http://127.0.0.1:7480/sindri/remote/off", false, false)]
    [InlineData("http://127.0.0.1:7480/sindri/remote", false, true)]
    [InlineData("http://127.0.0.1:7480/sindri/status", false, false)]
    [InlineData("http://127.0.0.1:7480/sindri/status", true, false)]
    [InlineData("http://127.0.0.1:7480/sindri/remote/pair-codes/other", false, false)]
    [InlineData("http://203.0.113.7:7480/sindri/remote/pair-codes", false, false)]
    public async Task A_session_sends_the_token_only_with_the_three_proven_calls_to_loopback(string url, bool launched, bool sends)
    {
        var session = new AgentSession(Terminal: false, Prover: false, Launch: launched ? "LCH-" + new string('a', 32) : null, OneOff: !launched);
        var headers = CallerHeaders.For(session, InMemoryHumanTokenStore.WithToken(), static _ => ValueTask.FromResult<RepoName?>(null));
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(url));

        await headers.Apply(request, TestContext.Current.CancellationToken);

        Assert.Equal("session", Assert.Single(request.Headers.GetValues(SindriHeaders.Caller)));
        Assert.Equal(sends, request.Headers.Contains(SindriHeaders.Token));
    }
}
