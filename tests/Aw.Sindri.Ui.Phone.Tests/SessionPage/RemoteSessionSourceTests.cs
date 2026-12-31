using System.Net;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>A session's conversation through Sindri's chat routes (issue 7040).</summary>
[Lane(TestLane.Unit)]
public sealed class RemoteSessionSourceTests : IDisposable
{
    private const string Route = "/sindri/sessions/claude-code/s1/messages";
    private const string Chat = """{"conversation":"a","state":"working","messages":[{"seq":4,"from":"agent","at":"2026-01-01T09:14:00+00:00","text":"Ready.","cut":false}],"earlier":true,"more":false,"continues":true,"canSend":false,"before":4}""";

    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly RemoteSessionSource _source;

    public RemoteSessionSourceTests()
    {
        _http = new HttpClient(_sindri);
        var client = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, new FakeTimeProvider(KnownInstants.Epoch));
        _source = new RemoteSessionSource(client, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1"));
    }

    [Fact]
    public async Task A_read_asks_after_its_place_and_tells_whether_the_session_takes_messages()
    {
        _sindri.On("GET " + Route, Chat);

        var read = (await _source.Read(3, "a b", TestContext.Current.CancellationToken)).Value;

        Assert.Equal("?after=3&conversation=a%20b", Assert.Single(_sindri.Queries));
        Assert.Equal((false, null), (read.CanSend, read.Closed));
        Assert.Equal(("a", "working", true, true, 4), (read.Chat.Conversation, read.Chat.State, read.Chat.Earlier, read.Chat.Continues, read.Chat.Before));
        Assert.Equal("Ready.", Assert.Single(read.Chat.Messages).Text);
    }

    // why: without the name Sindri can't tell that a resumed agent goes on in the same transcript
    [Fact]
    public async Task A_read_without_a_place_still_names_the_conversation()
    {
        _sindri.On("GET " + Route, Chat);

        _ = await _source.Read(after: null, "a", TestContext.Current.CancellationToken);

        Assert.Equal("?conversation=a", Assert.Single(_sindri.Queries));
    }

    [Fact]
    public async Task Older_messages_are_asked_before_a_place()
    {
        _sindri.On("GET " + Route, Chat);

        var older = (await _source.ReadOlder(4, "a", TestContext.Current.CancellationToken)).Value;

        Assert.Equal("?before=4&conversation=a", Assert.Single(_sindri.Queries));
        Assert.Equal("Ready.", Assert.Single(older.Messages).Text);
    }

    [Fact]
    public async Task A_message_is_posted_with_its_id_and_conversation()
    {
        _sindri.On("POST " + Route, """{"id":"m1","outcome":"delivered"}""");

        var sent = (await _source.Send(new MateMessageBody("m1", "go on", "a"), TestContext.Current.CancellationToken)).Value;

        Assert.Equal("""{"id":"m1","text":"go on","conversation":"a"}""", Assert.Single(_sindri.Sent));
        Assert.Equal("delivered", sent.Outcome);
    }

    // why: a Sindri without the routes refuses them to a phone like any unknown route, and a bare 404 comes from one asked directly
    [Theory]
    [InlineData(HttpStatusCode.Forbidden, """{"title":"SND-AUTH-002","detail":"not open to a paired device"}""")]
    [InlineData(HttpStatusCode.NotFound, "")]
    public async Task A_computer_that_gives_the_phone_no_chat_is_not_an_error(HttpStatusCode status, string body)
    {
        _sindri.On("GET " + Route, body, status);

        var read = (await _source.Read(after: null, conversation: null, TestContext.Current.CancellationToken)).Value;

        Assert.Equal("Sindri on the computer doesn't give this phone the chat yet. Use the terminal.", read.Closed);
        Assert.Equal((false, null), (read.CanSend, read.Chat.Conversation));
    }

    [Fact]
    public async Task Another_refusal_stays_an_error()
    {
        _sindri.On("GET " + Route, """{"title":"SND-SESSION-404","detail":"no live session has that ref"}""", HttpStatusCode.NotFound);

        var read = await _source.Read(after: null, conversation: null, TestContext.Current.CancellationToken);

        Assert.Equal("SND-SESSION-404", read.Error.Code);
    }

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }
}
