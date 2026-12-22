using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Host;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// What opens this machine to another device is the owner's alone (REQ-13, issue 5561): an agent session on Sindri's own port can't turn remote access on or mint a pair code, and neither can a
/// session Sindri launched that claims to be the human and sends the human's token. What only closes it (off, revoke) and reading the status are open to a session, as other commands are.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteSessionRefusalTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    [Theory]
    [InlineData("/sindri/remote/on", false)]
    [InlineData("/sindri/remote/on", true)]
    [InlineData("/sindri/remote/pair-codes", false)]
    [InlineData("/sindri/remote/pair-codes", true)]
    public async Task A_session_is_refused_what_opens_this_machine(string path, bool claimsToBeTheHuman)
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);

        var answer = await host.Owner.Ask(CallerRequests.Post(path, json: null, Session(claimsToBeTheHuman)));

        Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (answer.Status, answer.Code));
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
