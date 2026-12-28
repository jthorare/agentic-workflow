using System.Globalization;
using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing.Mate;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.Mate;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The two chat routes of the Mate through the real host (issue 5668): the owner and a paired device with a live credential use them, and nobody else does.
/// The terminal and the transcript are fakes: nothing here starts an agent or types anywhere.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteMateChatTests : IAsyncLifetime
{
    private const string Route = "/sindri/mate/messages";

    private readonly FakeMateTerminal _terminal = new();
    private readonly FakeMateTranscript _transcript = new();
    private readonly RemoteHost _host;

    public RemoteMateChatTests()
    {
        _transcript.Lines[MateChatWorld.Session] = [new(7, Yours: false, KnownInstants.Epoch, "private words")];
        _host = new RemoteHost
        {
            More = services => _ = services.AddSingleton<IMateTerminal>(_terminal)
                .AddSingleton<IMateTranscript>(_transcript)
                .AddSingleton<ISessionSnapshot>(new OneMate())
                .AddSingleton<IMateRexHost>(new MateChatWorld.CountingRex()),
        };
    }

    public async ValueTask InitializeAsync()
    {
        await _host.InitializeAsync();
        Assert.Equal(HttpStatusCode.OK, (await _host.On()).Status);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task A_paired_device_reads_the_chat_and_writes_into_it_once()
    {
        var (_, credential) = await _host.Device();

        var read = await _host.Remote.Ask(CallerRequests.Get(Route, RemoteHost.Bearer(credential)));
        var sent = await _host.Remote.Ask(CallerRequests.Post(Route, Body("hello"), RemoteHost.Bearer(credential)));
        var again = await _host.Remote.Ask(CallerRequests.Post(Route, Body("hello"), RemoteHost.Bearer(credential)));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK), (read.Status, sent.Status, again.Status));
        using var body = JsonDocument.Parse(read.Body);
        Assert.Equal(["continues", "conversation", "earlier", "messages", "more", "state"], body.RootElement.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal), StringComparer.Ordinal);
        var message = Assert.Single(body.RootElement.GetProperty("messages").EnumerateArray());
        Assert.Equal((7, "mate", "private words"), (message.GetProperty("seq").GetInt32(), message.GetProperty("from").GetString(), message.GetProperty("text").GetString()));
        Assert.DoesNotContain(MateChatWorld.Session, read.Body, StringComparison.Ordinal);
        Assert.Contains("\"delivered\"", sent.Body, StringComparison.Ordinal);
        Assert.Equal(sent.Body, again.Body);
        Assert.Equal([(null, "hello")], _terminal.Typed);
    }

    // why: a client that doesn't send 'before' must see no change, to the byte (issue 6039)
    [Fact]
    public async Task A_read_without_before_answers_the_same_bytes_as_ever()
    {
        _transcript.Lines[MateChatWorld.Session] = [.. Enumerable.Range(1, 52).Select(static i => new MateLine(i, Yours: i % 2 == 0, KnownInstants.Epoch.AddSeconds(i), "words " + i.ToString(CultureInfo.InvariantCulture)))];
        var (_, credential) = await _host.Device();

        var newest = await _host.Remote.Ask(CallerRequests.Get(Route, RemoteHost.Bearer(credential)));
        var after = await _host.Remote.Ask(CallerRequests.Get(Route + "?after=50&conversation=" + MateChatWorld.Conversation(), RemoteHost.Bearer(credential)));

        Golden.Match(newest.Body + "\n" + after.Body, typeof(RemoteMateChatTests).Assembly, "Remote/Golden/mate-messages.txt", Normalization.None);
    }

    [Fact]
    public async Task A_paired_device_reads_older_messages()
    {
        _transcript.Lines[MateChatWorld.Session] = [.. Enumerable.Range(1, 120).Select(static i => new MateLine(i, Yours: false, KnownInstants.Epoch, "words"))];
        var (_, credential) = await _host.Device();
        var named = Route + "?conversation=" + MateChatWorld.Conversation();

        var older = await _host.Remote.Ask(CallerRequests.Get(named + "&before=71", RemoteHost.Bearer(credential)));
        var both = await _host.Remote.Ask(CallerRequests.Get(named + "&before=71&after=3", RemoteHost.Bearer(credential)));
        var wrong = await _host.Remote.Ask(CallerRequests.Get(named + "&before=900", RemoteHost.Bearer(credential)));

        Assert.Equal(HttpStatusCode.OK, older.Status);
        using var body = JsonDocument.Parse(older.Body);
        Assert.Equal((21, 50, true), (body.RootElement.GetProperty("before").GetInt32(), body.RootElement.GetProperty("messages").GetArrayLength(), body.RootElement.GetProperty("earlier").GetBoolean()));
        Assert.Equal((HttpStatusCode.BadRequest, "SND-CLI-003"), (both.Status, both.Code));
        Assert.Equal((HttpStatusCode.Conflict, "SND-MATE-014"), (wrong.Status, wrong.Code));
    }

    [Fact]
    public async Task The_owner_at_the_computer_uses_both()
    {
        var human = CallerRequests.Human(_host.Token.Value);

        Assert.Equal(HttpStatusCode.OK, (await _host.Owner.Ask(CallerRequests.Get(Route, human))).Status);
        Assert.Equal(HttpStatusCode.OK, (await _host.Owner.Ask(CallerRequests.Post(Route, Body("hello"), human))).Status);
        _ = Assert.Single(_terminal.Typed);
    }

    // why: a session at Sindri's own port needs no login, and one outside a sandbox can also read the owner's token; none of that opens the chat while it says it is a session
    [Fact]
    public async Task An_agent_session_is_refused_with_and_without_the_owners_token()
    {
        (string, string)[][] callers =
        [
            [],
            [("X-Sindri-Caller", "session")],
            [("X-Sindri-Caller", "session"), ("X-Sindri-Client", "mcp"), ("X-Sindri-Token", _host.Token.Value)],
        ];

        foreach (var headers in callers)
        {
            await Refused(_host.Owner, headers, HttpStatusCode.Forbidden, "SND-AUTH-002");
        }
    }

    // why: a launched session that claims to be the human stays a session (#1002), and a human without this start's token is nobody
    [Fact]
    public async Task A_caller_that_only_claims_to_be_the_human_is_refused()
    {
        await Refused(_host.Owner, [("X-Sindri-Caller", "human")], HttpStatusCode.Forbidden, "SND-AUTH-001");
        await Refused(_host.Owner, [("X-Sindri-Caller", "human"), ("X-Sindri-Token", "of-an-earlier-start")], HttpStatusCode.Forbidden, "SND-AUTH-001");
        await Refused(_host.Owner, [("X-Sindri-Caller", "human"), ("X-Sindri-Token", _host.Token.Value), ("X-Sindri-Launch-Secret", "s")], HttpStatusCode.Forbidden, "SND-AUTH-002");
    }

    [Fact]
    public async Task The_remote_port_asks_for_a_live_device_credential()
    {
        var (id, credential) = await _host.Device();
        Assert.Equal(HttpStatusCode.OK, (await _host.Revoke(id)).Status);

        foreach (var headers in new (string, string)[][] { [], RemoteHost.Bearer("not-a-credential"), RemoteHost.Bearer(credential), CallerRequests.Human(_host.Token.Value) })
        {
            await Refused(_host.Remote, headers, HttpStatusCode.Unauthorized, code: null);
        }
    }

    [Fact]
    public async Task A_body_without_its_fields_is_a_bad_request()
    {
        var (_, credential) = await _host.Device();

        foreach (var body in (string[])["{}", "[]", "{\"id\":null,\"text\":null,\"conversation\":null}"])
        {
            Assert.Equal(HttpStatusCode.BadRequest, (await _host.Remote.Ask(CallerRequests.Post(Route, body, RemoteHost.Bearer(credential)))).Status);
        }

        Assert.Empty(_terminal.Typed);
    }

    private async Task Refused(HttpClient client, (string, string)[] headers, HttpStatusCode status, string? code)
    {
        var read = await client.Ask(CallerRequests.Get(Route, headers));
        var sent = await client.Ask(CallerRequests.Post(Route, Body("hello"), headers));

        Assert.Equal((status, status), (read.Status, sent.Status));
        Assert.True(code is null || (string.Equals(code, read.Code, StringComparison.Ordinal) && string.Equals(code, sent.Code, StringComparison.Ordinal)), $"{read.Code} {sent.Code}");
        Assert.DoesNotContain("private words", read.Body, StringComparison.Ordinal);
        Assert.Empty(_terminal.Typed);
    }

    private static string Body(string text) =>
        JsonSerializer.Serialize(new { id = "0193f000-0000-7000-8000-000000000001", text, conversation = MateChatWorld.Conversation() });

    // why: the host's own collector looks at this machine; its passes are dropped
    private sealed class OneMate : ISessionSnapshot
    {
        public SessionSnapshot? Current { get; } = new([MateChatWorld.InTmux()], [], [], KnownInstants.Epoch);

        public void Publish(SessionSnapshot snapshot)
        {
        }
    }
}
