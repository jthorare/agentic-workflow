using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Remote;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The pairing exchange on the remote port (REQ-13): POST /app/pair with the code from 'sindri remote pair'. A page gets an HttpOnly, SameSite=Strict cookie
/// without Secure (the page is plain http on loopback) and never reads the credential; a native client asks for it once as a bearer. Three wrong codes burn
/// the code, and the whole port takes 10 attempts a minute.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemotePairingExchangeTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    private static readonly (string Name, string Value) _marker = (RemoteRequestRules.MarkerHeader, RemoteRequestRules.MarkerValue);

    // why: the tests of this class share one host and its 10-a-minute cap, so they run as one journey in a fixed order
    [Fact]
    public async Task A_page_and_a_native_client_pair_wrong_codes_burn_and_the_cap_holds()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var ct = TestContext.Current.CancellationToken;

        // no marker header: refused before the attempt counts (a plain form post can't send the header)
        var plainForm = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(await host.MintCode())));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-003"), (plainForm.Status, plainForm.Code));

        // attempt 1: a page pairs and gets the cookie, not the credential
        using var paired = await host.Remote.SendAsync(CallerRequests.Post("/app/pair", Body(await host.MintCode(), "my phone"), ("Origin", host.RemoteOrigin), _marker), ct);
        var pairedBody = await paired.Content.ReadAsStringAsync(ct);
        Assert.Equal(HttpStatusCode.OK, paired.StatusCode);
        var cookie = Assert.Single(paired.Headers.GetValues("Set-Cookie"));
        Assert.StartsWith(host.CookieName + "=", cookie, StringComparison.Ordinal);
        Assert.Contains("httponly", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("samesite=strict", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("path=/", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("secure", cookie, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain("domain=", cookie, StringComparison.OrdinalIgnoreCase);
        var credential = cookie[(host.CookieName.Length + 1)..cookie.IndexOf(';', StringComparison.Ordinal)];
        Assert.Equal(43, credential.Length);
        Assert.DoesNotContain(credential, pairedBody, StringComparison.Ordinal);
        Assert.Equal("my phone", JsonDocument.Parse(pairedBody).RootElement.GetProperty("name").GetString());
        var session = await host.Remote.Ask(CallerRequests.Get("/app/session", ("Cookie", host.CookieName + "=" + credential)));
        Assert.Equal("my phone", JsonDocument.Parse(session.Body).RootElement.GetProperty("name").GetString());

        // attempt 2: a page may not ask for the credential in the body
        var pageBearer = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(await host.MintCode(), transport: "bearer"), ("Origin", host.RemoteOrigin), _marker));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-002"), (pageBearer.Status, pageBearer.Code));

        // attempt 3: a native client gets it once and uses it as a bearer
        var native = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(await host.MintCode(), "laptop", "bearer"), _marker));
        Assert.Equal(HttpStatusCode.OK, native.Status);
        var bearer = JsonDocument.Parse(native.Body).RootElement.GetProperty("token").GetString() ?? string.Empty;
        Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(bearer)))).Status);

        // attempt 4: a text that can't be a code is refused and burns nothing
        var code = await host.MintCode();
        var notACode = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body("12345"), _marker));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-002"), (notACode.Status, notACode.Code));

        // attempts 5 to 7: three well-formed wrong codes burn the minted code; attempt 8: the right code no longer pairs
        const string Wrong = "00000-00000-00000-00000-000000";
        var first = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(Wrong), _marker));
        _ = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(Wrong), _marker));
        var third = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(Wrong), _marker));
        var right = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(code), _marker));
        Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-002"), (first.Status, first.Code));
        Assert.Contains("burned", third.Body, StringComparison.Ordinal);
        Assert.Equal((HttpStatusCode.Forbidden, "SND-REMOTE-002"), (right.Status, right.Code));

        // a used code pairs nobody else (attempt 9), and the audit holds the attempts without a code or a credential
        var ledger = await host.Owner.Ask(CallerRequests.Get("/sindri/ledger?type=command.handled&max=200", CallerRequests.Human(host.Token.Value)));
        Assert.Contains("PairDevice", ledger.Body, StringComparison.Ordinal);
        Assert.Contains("remote:pairing", ledger.Body, StringComparison.Ordinal);
        Assert.Contains("SND-REMOTE-002", ledger.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(credential, ledger.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(bearer, ledger.Body, StringComparison.Ordinal);
        Assert.DoesNotContain(code, ledger.Body, StringComparison.Ordinal);

        // attempts 9 and 10 pass the cap, the 11th is refused with when to come back; a paired device still works
        _ = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(Wrong), _marker));
        _ = await host.Remote.Ask(CallerRequests.Post("/app/pair", Body(Wrong), _marker));
        using var capped = await host.Remote.SendAsync(CallerRequests.Post("/app/pair", Body(await host.MintCode()), _marker), ct);
        Assert.Equal(HttpStatusCode.TooManyRequests, capped.StatusCode);
        Assert.Contains("SND-REMOTE-005", await capped.Content.ReadAsStringAsync(ct), StringComparison.Ordinal);
        Assert.InRange(int.Parse(Assert.Single(capped.Headers.GetValues("Retry-After")), System.Globalization.CultureInfo.InvariantCulture), 1, 60);
        Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(bearer)))).Status);
    }

    private static string Body(string code, string? name = null, string? transport = null) => JsonSerializer.Serialize(new { code, name, transport });
}
