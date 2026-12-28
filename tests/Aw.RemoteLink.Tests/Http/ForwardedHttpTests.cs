using System.Net;
using System.Net.Sockets;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Phone.Http;
using Microsoft.Extensions.Time.Testing;

namespace Aw.RemoteLink.Tests.Http;

[Lane(TestLane.Integration)]
public sealed class ForwardedHttpTests : IAsyncDisposable
{
    private const string Id = "0123456789abcdef0123456789abcdef";
    private static readonly DeviceCredential _credential = new("scratch-credential");
    private readonly CannedServer _server = new();
    private readonly FakeTimeProvider _clock = new();
    private readonly ForwardedHttp _http;

    public ForwardedHttpTests()
    {
        _http = new ForwardedHttp(_clock);
    }

    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    public async ValueTask DisposeAsync()
    {
        _http.Dispose();
        await _server.DisposeAsync();
    }

    [Fact]
    public async Task A_Sindri_remote_port_answers_with_its_install_id()
    {
        _ = _server.On("/app/ready", "200 OK", $$"""{"service":"sindri-remote","installId":"{{Id}}"}""");

        Assert.Equal(new ReachedAnswer(ReachKind.Sindri, InstallId.Create(Id).Value), await _http.Reached(_server.Port, Ct));
    }

    [Theory]
    [InlineData("200 OK", """{"service":"other","installId":"0123456789abcdef0123456789abcdef"}""", ReachKind.NotSindri)]
    [InlineData("200 OK", """{"service":"sindri-remote","installId":"short"}""", ReachKind.NotSindri)]
    [InlineData("200 OK", "<html>", ReachKind.NotSindri)]
    [InlineData("404 Not Found", "{}", ReachKind.NotSindri)]
    [InlineData("503 Service Unavailable", "{}", ReachKind.NoAnswer)]
    public async Task Any_other_answer_is_not_a_Sindri(string status, string body, ReachKind expected)
    {
        _ = _server.On("/app/ready", status, body);

        Assert.Equal(expected, (await _http.Reached(_server.Port, Ct)).Kind);
    }

    [Fact]
    public async Task A_port_where_nothing_listens_is_NoAnswer_for_each_call()
    {
        var closed = Ssh.ScratchSshd.FreePort();

        Assert.Equal(ReachKind.NoAnswer, (await _http.Reached(closed, Ct)).Kind);
        Assert.Equal(CheckKind.NoAnswer, (await _http.Check(closed, _credential, Ct)).Kind);
        Assert.True((await _http.Pair(closed, new PairCode("code"), "phone", Ct)).IsError);
    }

    [Fact]
    public async Task A_computer_that_takes_the_call_and_says_nothing_is_NoAnswer_after_the_limit_and_never_a_cancellation()
    {
        using var silent = Silent();
        var port = ((IPEndPoint)silent.LocalEndpoint).Port;

        var reached = _http.Reached(port, Ct).AsTask();
        var check = _http.Check(port, _credential, Ct).AsTask();
        var pair = _http.Pair(port, new PairCode("code"), "phone", Ct).AsTask();
        _clock.Advance(TimeSpan.FromSeconds(10));

        Assert.Equal(ReachKind.NoAnswer, (await reached).Kind);
        Assert.Equal(CheckKind.NoAnswer, (await check).Kind);
        Assert.True((await pair).IsError);
    }

    [Fact]
    public async Task The_callers_own_cancel_ends_the_call_as_a_cancellation()
    {
        using var silent = Silent();
        using var person = new CancellationTokenSource();
        var reached = _http.Reached(((IPEndPoint)silent.LocalEndpoint).Port, person.Token).AsTask();

        await person.CancelAsync();

        _ = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => reached);
    }

    // The system takes the connection, and nobody reads it.
    private static TcpListener Silent()
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        return listener;
    }

    [Fact]
    public async Task An_answer_over_64_KB_is_not_read()
    {
        _ = _server.On("/app/ready", "200 OK", $$"""{"service":"sindri-remote","installId":"{{Id}}","x":"{{new string('x', 70_000)}}"}""");

        Assert.Equal(ReachKind.NotSindri, (await _http.Reached(_server.Port, Ct)).Kind);
    }

    [Fact]
    public async Task A_redirect_is_not_followed_so_the_credential_goes_to_one_address_only()
    {
        await using var other = new CannedServer();
        _ = _server.On("/sindri/ping", "302 Found", "{}", string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Location: http://127.0.0.1:{other.Port}/sindri/ping"));

        Assert.Equal(CheckKind.Other, (await _http.Check(_server.Port, _credential, Ct)).Kind);
        Assert.Empty(other.Asked);
    }

    [Theory]
    [InlineData("200 OK", """{"pid":42,"epoch":7,"apiVersion":"1"}""", CheckKind.Ok)]
    [InlineData("200 OK", "{}", CheckKind.Other)]
    [InlineData("401 Unauthorized", "{}", CheckKind.Lost)]
    [InlineData("403 Forbidden", "{}", CheckKind.Other)]
    [InlineData("503 Service Unavailable", "{}", CheckKind.Other)]
    [InlineData("503 Service Unavailable", """{"title":"SND-REMOTE-009"}""", CheckKind.DataUnreadable)]
    [InlineData("503 Service Unavailable", """{"title":"SND-REMOTE-004"}""", CheckKind.Other)]
    public async Task Only_a_401_ends_the_access(string status, string body, CheckKind expected)
    {
        _ = _server.On("/sindri/ping", status, body);

        Assert.Equal(expected, (await _http.Check(_server.Port, _credential, Ct)).Kind);
        Assert.Contains("X-Sindri-Token: scratch-credential", Assert.Single(_server.Asked), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Pairing_sends_the_marker_and_no_origin_and_gives_the_credential()
    {
        _ = _server.On("/app/pair", "200 OK", """{"deviceId":"dev_1","name":"joi's phone","token":"fresh"}""");

        var paired = await _http.Pair(_server.Port, new PairCode("ABCD-EFGH"), "joi's \"phone\"", Ct);

        Assert.Equal(new PairedDevice(new DeviceId("dev_1"), new DeviceCredential("fresh")), paired.Value);
        var asked = Assert.Single(_server.Asked);
        Assert.Contains("X-Sindri-Remote: 1", asked, StringComparison.Ordinal);
        Assert.Contains("\"code\":\"ABCD-EFGH\"", asked, StringComparison.Ordinal);
        Assert.DoesNotContain("Origin:", asked, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_refused_pairing_names_the_status_and_never_the_code()
    {
        _ = _server.On("/app/pair", "429 Too Many Requests", "{}");

        var paired = await _http.Pair(_server.Port, new PairCode("ABCD-EFGH"), "phone", Ct);

        Assert.Equal(RemoteLinkErrors.PairRefused.Code, paired.Error.Code);
        Assert.Contains("429", paired.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("ABCD", paired.Error.Message, StringComparison.Ordinal);
    }

    // why: 'sindri remote connect' shows these words on a computer
    [Fact]
    public async Task A_pair_call_that_nothing_answers_says_so_for_a_phone_and_a_computer()
    {
        var paired = await _http.Pair(Ssh.ScratchSshd.FreePort(), new PairCode("ABCD-EFGH"), "phone", Ct);

        Assert.StartsWith("Nothing answered the pair call.", paired.Error.Message, StringComparison.Ordinal);
    }

    // why: the code of the refusal picks the words, never its text
    [Theory]
    [InlineData("403 Forbidden", "SND-REMOTE-002", "Try again for a new one")]
    [InlineData("429 Too Many Requests", "SND-REMOTE-005", "Wait a minute")]
    [InlineData("503 Service Unavailable", "SND-REMOTE-004", "'sindri remote status'")]
    [InlineData("503 Service Unavailable", "SND-REMOTE-009", "can't read its own data")]
    [InlineData("503 Service Unavailable", "SND-LEDGER-002", "can't read its own data")]
    [InlineData("500 Internal Server Error", "SND-SOMETHING-001", "Update Sindri on both sides")]
    public async Task A_refused_pairing_says_what_to_do_by_the_code(string status, string code, string words)
    {
        _ = _server.On("/app/pair", status, $$"""{"title":"{{code}}","detail":"127.0.0.1:7411 /Users/alex/x"}""");

        var paired = await _http.Pair(_server.Port, new PairCode("ABCD-EFGH"), "phone", Ct);

        Assert.Equal(RemoteLinkErrors.PairRefused.Code, paired.Error.Code);
        Assert.Contains(words, paired.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("127.0.0.1", paired.Error.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("/Users/", paired.Error.Message, StringComparison.Ordinal);
    }
}
