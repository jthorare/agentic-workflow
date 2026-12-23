using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The pairing exchange on the remote port (REQ-13): POST /app/pair with the code from 'sindri remote pair'. Every client, a page too, gets the credential
/// once in the answer and keeps it itself; the port sets no cookie. A right code always pairs. Only wrong codes spend the port's 10 a minute, so nothing a
/// stranger sends can lock the owner out.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemotePairingExchangeTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    private const int RemotePairLimiterPerMinute = Host.Remote.RemotePairLimiter.PerMinute;
    private const string Wrong = "00000-00000-00000-00000-000000";
    private static readonly (string Name, string Value) _marker = (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue);

    // why: the steps share one host and its 10-a-minute cap on wrong codes, so they run as one journey in a fixed order
    [Fact]
    public async Task A_page_and_a_native_client_pair_wrong_codes_meet_the_cap_and_a_right_code_still_pairs()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var ct = TestContext.Current.CancellationToken;

        // no marker header: refused (a plain form post can't send the header)
        var plainForm = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(await host.MintCode())));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-003"), (plainForm.Status, plainForm.Code));

        // a page pairs: the credential is in the answer, once, and there is no cookie
        using var paired = await host.Remote.SendAsync(CallerRequests.Post("/app/pair", Body(await host.MintCode(), "my phone"), host.Page()), ct);
        var pairedBody = JsonDocument.Parse(await paired.Content.ReadAsStringAsync(ct)).RootElement;
        Assert.Equal(HttpStatusCode.OK, paired.StatusCode);
        Assert.False(paired.Headers.Contains("Set-Cookie"));
        Assert.Equal("no-store", paired.Headers.CacheControl?.ToString());
        var credential = pairedBody.GetProperty("token").GetString() ?? string.Empty;
        Assert.Equal(43, credential.Length);
        Assert.Equal("my phone", pairedBody.GetProperty("name").GetString());
        var session = await host.Remote.Ask(CallerRequests.Get("/app/session", [.. RemoteHost.Bearer(credential), ("Origin", host.RemoteOrigin)]));
        Assert.Equal("my phone", JsonDocument.Parse(session.Body).RootElement.GetProperty("name").GetString());

        // a native client sends no Origin; a body that still names a transport parses
        var native = await host.Remote.Ask(CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code = await host.MintCode(), name = "laptop", transport = "bearer" }), _marker));
        Assert.Equal(HttpStatusCode.OK, native.Status);
        var bearer = JsonDocument.Parse(native.Body).RootElement.GetProperty("token").GetString() ?? string.Empty;
        Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(bearer)))).Status);

        // a used code pairs nobody else
        var code = await host.MintCode();
        Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(code), _marker))).Status);
        var again = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(code), _marker));   // wrong code 1
        Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-002"), (again.Status, again.Code));

        var owners = await host.MintCode();
        await WrongCodesMeetTheCap(ct);

        // the owner's code still pairs: no number of wrong codes burns it or blocks it
        var owner = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(owners, "after the storm"), _marker));
        Assert.Equal(HttpStatusCode.OK, owner.Status);
        await TheAuditHoldsNoneOf(credential, bearer, owners);
    }

    // Wrong codes 2 to 10 are refused one by one; the 11th in the minute is told when to come back.
    private async Task WrongCodesMeetTheCap(CancellationToken ct)
    {
        for (var attempt = 2; attempt <= RemotePairLimiterPerMinute; attempt++)
        {
            var wrong = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(attempt % 2 == 0 ? Wrong : "12345"), _marker));
            Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-002"), (wrong.Status, wrong.Code));
        }

        using var capped = await host.Remote.SendAsync(CallerRequests.Post("/app/pair", Body(Wrong), _marker), ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, capped.StatusCode);
        Assert.Contains("SND-REMOTE-005", await capped.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.InRange(int.Parse(Assert.Single(capped.Headers.GetValues("Retry-After")), System.Globalization.CultureInfo.InvariantCulture), 1, 60);

        // past the cap nothing is written: an unpaired local program can't grow the ledger
        var before = await PairRows();
        for (var attempt = 0; attempt < 5; attempt++)
        {
            Assert.Equal(HttpStatusCode.TooManyRequests, (await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(attempt % 2 == 0 ? Wrong : "12345"), _marker))).Status);
        }

        Assert.Equal(before, await PairRows());
        var status = await host.Owner.Ask(CallerRequests.Get("/sindri/remote", CallerRequests.Human(host.Token.Value)));
        Assert.Contains("\"wrongCodesRefused\":6", status.Body, StringComparison.Ordinal);   // the owner still sees it
    }

    // The pairing attempts the ledger holds.
    private async Task<int> PairRows()
    {
        var ledger = await host.Owner.Ask(CallerRequests.Get("/sindri/ledger?type=command.handled&max=200", CallerRequests.Human(host.Token.Value)));
        var rows = ledger.Body.Split("remote:pairing").Length - 1;
        Assert.InRange(rows, RemotePairLimiterPerMinute, 199);   // the attempts under the cap are there
        return rows;
    }

    // The ledger holds the attempts without a code or a credential.
    private async Task TheAuditHoldsNoneOf(params string[] secrets)
    {
        var ledger = await host.Owner.Ask(CallerRequests.Get("/sindri/ledger?type=command.handled&max=200", CallerRequests.Human(host.Token.Value)));
        Assert.Contains("PairDevice", ledger.Body, StringComparison.Ordinal);
        Assert.Contains("remote:pairing", ledger.Body, StringComparison.Ordinal);
        Assert.All(secrets, secret => Assert.DoesNotContain(secret, ledger.Body, StringComparison.Ordinal));
    }

    private static string Body(string code, string? name = null) => JsonSerializer.Serialize(new { code, name });
}
