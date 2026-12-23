using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Host;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// An agent session may run every remote verb (owner, 2026-12-22: "it could be an agent either"): turn remote access on and off, mint a pair code, revoke. The code still
/// pairs one device only, and the ledger's row of the mint names the session. A paired device's own limits are <see cref="RemoteScopeTests"/>'.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteSessionTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_session_turns_remote_access_on_and_pairs_a_device(bool claimsToBeTheHuman)
    {
        var session = Session(claimsToBeTheHuman);
        Assert.Equal(HttpStatusCode.OK, (await host.Owner.Ask(CallerRequests.Post("/sindri/remote/on", json: null, session))).Status);

        var minted = await host.Owner.Ask(CallerRequests.Post("/sindri/remote/pair-codes", json: null, session));
        Assert.Equal(HttpStatusCode.OK, minted.Status);
        var code = JsonDocument.Parse(minted.Body).RootElement.GetProperty("code").GetString();
        var paired = await host.Remote.Ask(CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code, name = "a session's phone" }), host.Page()));

        Assert.Equal(HttpStatusCode.OK, paired.Status);
        var credential = JsonDocument.Parse(paired.Body).RootElement.GetProperty("token").GetString() ?? string.Empty;
        Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(credential)))).Status);
        var again = await host.Remote.Ask(CallerRequests.Post("/app/pair", JsonSerializer.Serialize(new { code }), host.Page()));
        Assert.Equal("SND-REMOTE-002", again.Code);

        var rows = await host.Owner.Ask(CallerRequests.Get("/sindri/ledger?type=command.handled&max=200", CallerRequests.Human(host.Token.Value)));
        Assert.Contains(JsonDocument.Parse(rows.Body).RootElement.GetProperty("events").EnumerateArray(), static e =>
            e.GetRawText() is var row && row.Contains("MintPairCode", StringComparison.Ordinal) && row.Contains("\"session:", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task A_session_may_revoke_a_device_and_turn_remote_access_off(bool claimsToBeTheHuman)
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (id, credential) = await host.Device();
        var session = Session(claimsToBeTheHuman);
        Assert.Equal(HttpStatusCode.OK, (await host.Owner.Ask(CallerRequests.Get("/sindri/remote", session))).Status);

        Assert.Equal(HttpStatusCode.OK, (await host.Owner.Ask(CallerRequests.Post($"/sindri/remote/devices/{id.Value}/revoke", json: null, session))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(credential)))).Status);
        Assert.Equal(HttpStatusCode.OK, (await host.Owner.Ask(CallerRequests.Post("/sindri/remote/off", json: null, session))).Status);
    }

    private (string Name, string Value)[] Session(bool claimsToBeTheHuman) => claimsToBeTheHuman
        ? [.. CallerRequests.Human(host.Token.Value), (SindriHeaders.LaunchSecret, "proof")]
        : [(SindriHeaders.Caller, "session"), (SindriHeaders.Repo, "aw")];
}
