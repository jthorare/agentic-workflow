using System.Net;
using System.Text.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Tunnel;
using Aw.Sindri.Infrastructure.Tunnel;

namespace Aw.Sindri.Tests.Tunnel;

/// <summary>The HTTP the app speaks through the forward: a probe as the device, a pairing exchange, and no secret in a URL, a header or an error.</summary>
public sealed class HttpTunnelLinkTests
{
    private const string Secret = "tok-secret-1";
    private const string Code = "ABCDE-FGHJK-MNPQR-STVWX-YZ0123";

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    [Fact, Trait("Lane", "unit")]
    public async Task Check_sends_the_token_in_the_header_to_the_ping_path_and_returns_who_answered()
    {
        var handler = new TunnelHandler(HttpStatusCode.OK, "{\"pid\":900,\"epoch\":3}");
        using var link = new HttpTunnelLink(handler);

        var ping = await link.Check(50001, new DeviceToken(Secret), Token);

        Assert.Equal(new Ping(900, 3), ping.Value);
        var seen = Assert.Single(handler.Seen);
        Assert.Equal(("GET", "http://127.0.0.1:50001/sindri/ping"), (seen.Method, seen.Url));
        Assert.Contains($"X-Sindri-Token: {Secret}", seen.Headers, StringComparison.Ordinal);
        Assert.DoesNotContain(Secret, seen.Url, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Check_reads_a_401_as_a_revoked_device_without_the_token_in_the_message()
    {
        using var link = new HttpTunnelLink(new TunnelHandler(HttpStatusCode.Unauthorized, string.Empty));

        var ping = await link.Check(50001, new DeviceToken(Secret), Token);

        Assert.Equal(SindriErrors.DeviceRevoked.Code, ping.Error.Code);
        Assert.DoesNotContain(Secret, ping.Error.Message, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.Forbidden)]
    [InlineData(HttpStatusCode.ServiceUnavailable)]
    public async Task Check_never_reads_a_closed_route_or_remote_access_off_as_a_revoke(HttpStatusCode status)
    {
        using var link = new HttpTunnelLink(new TunnelHandler(status, string.Empty));

        Assert.Equal(SindriErrors.TunnelFailed.Code, (await link.Check(50001, new DeviceToken(Secret), Token)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Check_reads_a_connection_that_fails_as_a_tunnel_failure()
    {
        using var link = new HttpTunnelLink(new TunnelHandler(HttpStatusCode.OK, string.Empty, new HttpRequestException("refused")));

        var ping = await link.Check(50001, new DeviceToken(Secret), Token);

        Assert.Equal(SindriErrors.TunnelFailed.Code, ping.Error.Code);
        Assert.DoesNotContain(Secret, ping.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Check_reads_a_500_as_a_tunnel_failure()
    {
        using var link = new HttpTunnelLink(new TunnelHandler(HttpStatusCode.InternalServerError, string.Empty));

        Assert.Equal(SindriErrors.TunnelFailed.Code, (await link.Check(50001, new DeviceToken(Secret), Token)).Error.Code);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Reached_asks_app_ready_with_no_credential_and_returns_the_install_id()
    {
        var handler = new TunnelHandler(HttpStatusCode.OK, """{"service":"sindri-remote","installId":"0123456789abcdef0123456789abcdef"}""");
        using var link = new HttpTunnelLink(handler);

        Assert.Equal("0123456789abcdef0123456789abcdef", await link.Reached(50001, Token));
        var seen = Assert.Single(handler.Seen);
        Assert.Equal(("GET", "http://127.0.0.1:50001/app/ready"), (seen.Method, seen.Url));
        Assert.DoesNotContain("X-Sindri-Token", seen.Headers, StringComparison.Ordinal);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.OK, "<html>some other server</html>")]
    [InlineData(HttpStatusCode.OK, """{"service":"another","installId":"x"}""")]
    [InlineData(HttpStatusCode.NotFound, "")]
    public async Task Reached_is_empty_when_what_answers_is_not_a_sindri_remote_port(HttpStatusCode status, string body)
    {
        using var link = new HttpTunnelLink(new TunnelHandler(status, body));

        Assert.Equal(string.Empty, await link.Reached(50001, Token));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Reached_is_null_when_the_connection_fails()
    {
        using var link = new HttpTunnelLink(new TunnelHandler(HttpStatusCode.OK, string.Empty, new HttpRequestException("refused")));

        Assert.Null(await link.Reached(50001, Token));
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pair_posts_the_code_and_name_in_the_body_only_and_returns_the_device_and_token()
    {
        var handler = new TunnelHandler(HttpStatusCode.OK, """{"deviceId":"dev_1","name":"joi-laptop","token":"tok"}""");
        using var link = new HttpTunnelLink(handler);

        var paired = (await link.Pair(50001, new PairCode(Code), "joi-laptop", Token)).Value;

        Assert.Equal("dev_1", paired.Device);
        Assert.Equal("tok", paired.Token.Value);
        var seen = Assert.Single(handler.Seen);
        Assert.Equal(("POST", "http://127.0.0.1:50001/app/pair"), (seen.Method, seen.Url));
        using var body = JsonDocument.Parse(seen.Body);
        Assert.Equal(Code, body.RootElement.GetProperty("code").GetString());
        Assert.Equal("joi-laptop", body.RootElement.GetProperty("name").GetString());
        Assert.Equal("bearer", body.RootElement.GetProperty("transport").GetString());
        Assert.Contains("X-Sindri-Remote: 1", seen.Headers, StringComparison.Ordinal);
        Assert.DoesNotContain("Origin", seen.Headers, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, seen.Url, StringComparison.Ordinal);
        Assert.DoesNotContain(Code, seen.Headers, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pair_reads_a_401_as_an_unreadable_answer_whose_message_holds_no_code()
    {
        using var link = new HttpTunnelLink(new TunnelHandler(HttpStatusCode.Unauthorized, string.Empty));

        var paired = await link.Pair(50001, new PairCode(Code), "joi-laptop", Token);

        Assert.Equal(SindriErrors.RemoteAnswerUnreadable.Code, paired.Error.Code);
        Assert.DoesNotContain(Code, paired.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Pair_with_no_answer_is_a_tunnel_failure_whose_message_holds_no_code()
    {
        using var link = new HttpTunnelLink(new TunnelHandler(HttpStatusCode.OK, string.Empty, new HttpRequestException("refused")));

        var paired = await link.Pair(50001, new PairCode(Code), "joi-laptop", Token);

        Assert.Equal(SindriErrors.TunnelFailed.Code, paired.Error.Code);
        Assert.DoesNotContain(Code, paired.Error.Message, StringComparison.Ordinal);
    }

    [Fact, Trait("Lane", "unit")]
    public void The_production_transport_follows_no_redirect()
    {
        using var handler = HttpTunnelLink.Handler();

        Assert.False(handler.AllowAutoRedirect);
        Assert.False(handler.UseProxy);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task A_redirect_to_a_pair_ends_in_an_error_after_one_request(HttpStatusCode status)
    {
        var handler = new TunnelHandler(status, string.Empty);
        using var link = new HttpTunnelLink(handler);

        var paired = await link.Pair(50001, new PairCode(Code), "joi-laptop", Token);

        Assert.True(paired.IsError);
        Assert.Single(handler.Seen);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task A_redirect_to_a_probe_ends_in_an_error_after_one_request(HttpStatusCode status)
    {
        var handler = new TunnelHandler(status, string.Empty);
        using var link = new HttpTunnelLink(handler);

        var ping = await link.Check(50001, new DeviceToken(Secret), Token);

        Assert.True(ping.IsError);
        Assert.Single(handler.Seen);
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData(HttpStatusCode.TemporaryRedirect)]
    [InlineData(HttpStatusCode.PermanentRedirect)]
    public async Task A_redirect_to_the_ready_check_is_not_a_sindri_remote_port(HttpStatusCode status)
    {
        var handler = new TunnelHandler(status, string.Empty);
        using var link = new HttpTunnelLink(handler);

        Assert.Equal(string.Empty, await link.Reached(50001, Token));
        Assert.Single(handler.Seen);
    }
}
