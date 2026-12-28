using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing.Mate;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Remote;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.SessionChat;

/// <summary>The chat routes of a session through the real host (issue 7040). The terminal and the transcript are fakes: nothing here starts an agent or types anywhere.</summary>
[Lane(TestLane.Integration)]
public sealed class SessionChatRoutesTests : IAsyncLifetime
{
    private const string Route = "/sindri/sessions/claude-code/" + SessionChatWorld.Session + "/messages";

    private readonly FakeSessionTyping _typing = new();
    private readonly FakeMateTranscript _transcript = new();
    private readonly RemoteHost _host;

    public SessionChatRoutesTests()
    {
        _transcript.Lines[SessionChatWorld.Session] = [new(7, Yours: false, KnownInstants.Epoch, "private words")];
        _host = new RemoteHost
        {
            More = services => _ = services.AddSingleton<ISessionTyping>(_typing)
                .AddSingleton<IMateTranscript>(_transcript)
                .AddSingleton<ISessionSnapshot>(new OneSession()),
        };
    }

    public async ValueTask InitializeAsync()
    {
        await _host.InitializeAsync();
        Assert.Equal(HttpStatusCode.OK, (await _host.On()).Status);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task The_owner_reads_and_writes_once_in_the_mates_shapes_with_canSend()
    {
        var human = CallerRequests.Human(_host.Token.Value);

        var read = await _host.Owner.Ask(CallerRequests.Get(Route, human));
        var sent = await _host.Owner.Ask(CallerRequests.Post(Route, Body(), human));
        var again = await _host.Owner.Ask(CallerRequests.Post(Route, Body(), human));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK), (read.Status, sent.Status, again.Status));
        using var body = JsonDocument.Parse(read.Body);
        Assert.Equal(["canSend", "continues", "conversation", "earlier", "messages", "more", "state"], body.RootElement.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        Assert.Equal("agent", Assert.Single(body.RootElement.GetProperty("messages").EnumerateArray()).GetProperty("from").GetString());
        Assert.Equal(sent.Body, again.Body);
        Assert.Contains("\"delivered\"", sent.Body, StringComparison.Ordinal);
        Assert.Equal([(SessionChatWorld.Tmux, "hello")], _typing.Typed);
    }

    // why: the owner has not allowed a paired phone these rights yet, so the routes are closed to it
    [Fact]
    public async Task A_paired_device_and_an_agent_session_are_refused()
    {
        var (_, credential) = await _host.Device();

        var phoneRead = await _host.Remote.Ask(CallerRequests.Get(Route, RemoteHost.Bearer(credential)));
        var phoneSent = await _host.Remote.Ask(CallerRequests.Post(Route, Body(), RemoteHost.Bearer(credential)));
        var agentRead = await _host.Owner.Ask(CallerRequests.Get(Route, [("X-Sindri-Caller", "session")]));
        var agentSent = await _host.Owner.Ask(CallerRequests.Post(Route, Body(), [("X-Sindri-Caller", "session")]));

        Assert.All([phoneRead, phoneSent, agentRead, agentSent], static answer => Assert.Equal((HttpStatusCode.Forbidden, "SND-AUTH-002"), (answer.Status, answer.Code)));
        Assert.DoesNotContain("private words", phoneRead.Body + agentRead.Body, StringComparison.Ordinal);
        Assert.Empty(_typing.Typed);
    }

    private static string Body() => JsonSerializer.Serialize(new { id = SessionChatWorld.Id(1), text = "hello", conversation = SessionChatWorld.Conversation() });

    // why: the host's own collector looks at this machine; its passes are dropped
    private sealed class OneSession : ISessionSnapshot
    {
        public SessionSnapshot? Current { get; } = new([SessionChatWorld.InTmux()], [], [], KnownInstants.Epoch);

        public void Publish(SessionSnapshot snapshot)
        {
        }
    }
}
