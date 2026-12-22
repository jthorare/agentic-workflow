using System.Net;
using Aw.Kernel.Testing;
using Aw.Sindri.Host;
using Aw.Sindri.Tests.Callers;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// Who may connect to this machine is the owner's alone (REQ-13, issue 5561). An agent session on Sindri's own port is refused every call that changes it, though it may run other commands and
/// read the status, and so is a session Sindri launched that claims to be the human and sends the human's token. A refused call changes nothing.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteSessionRefusalTests(RemoteHost host) : IClassFixture<RemoteHost>
{
    [Fact]
    public async Task A_session_and_a_launched_session_with_the_humans_token_may_not_change_who_connects()
    {
        Assert.Equal(HttpStatusCode.OK, (await host.On()).Status);
        var (id, credential) = await host.Device();
        (string Name, string Value)[] session = [(SindriHeaders.Caller, "session"), (SindriHeaders.Repo, "aw")];
        (string Name, string Value)[] launched = [.. CallerRequests.Human(host.Token.Value), (SindriHeaders.LaunchSecret, "proof")];
        string[] writes = ["/sindri/remote/off", "/sindri/remote/on", "/sindri/remote/pair-codes", $"/sindri/remote/devices/{id.Value}/revoke"];

        var answers = new List<(string Call, Answer Answer)>();
        foreach (var caller in ((string Name, string Value)[][])[session, launched])
        {
            Assert.Equal(HttpStatusCode.OK, (await host.Owner.Ask(CallerRequests.Get("/sindri/remote", caller))).Status);
            foreach (var path in writes)
            {
                answers.Add((path, await host.Owner.Ask(CallerRequests.Post(path, json: null, caller))));
            }
        }

        Assert.All(answers, static a => Assert.Equal((a.Call, HttpStatusCode.Forbidden, "SND-AUTH-002"), (a.Call, a.Answer.Status, a.Answer.Code)));
        Assert.Equal(HttpStatusCode.OK, (await host.Remote.Ask(CallerRequests.Get("/sindri/status", RemoteHost.Bearer(credential)))).Status);   // still on, still paired
    }
}
