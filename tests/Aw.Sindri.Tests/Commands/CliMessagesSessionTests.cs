using System.Net;
using System.Text.Json.Nodes;
using Aw.Sindri.Core.Auth;
using Aw.Sindri.Core.Messages;
using Aw.Sindri.Features.GetMessagesStatus;
using Aw.Sindri.Features.GetMessageThread;
using Aw.Sindri.Features.ListConversations;
using Aw.Sindri.Features.ListMessageRows;
using Aw.Sindri.Features.SearchMessages;
using Aw.Sindri.Host;
using Aw.Sindri.Host.Commands;
using Aw.Sindri.Testing;
using static Aw.Sindri.Tests.Commands.CliMessagesVerbsTests;

namespace Aw.Sindri.Tests.Commands;

/// <summary>
/// The 'sindri messages' reads as an agent session runs them (messages spec §8.4, §11, W17): ids and counts only, never text or a name, even when a body
/// holds some; 'show' and 'search' refused before any call. And '--json' of every read: the route's body as received.
/// </summary>
public sealed class CliMessagesSessionTests : IDisposable
{
    private readonly StringWriter _out = new();
    private readonly StringWriter _error = new();

    public void Dispose()
    {
        _out.Dispose();
        _error.Dispose();
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private static IHumanTokenStore NoToken => new InMemoryHumanTokenStore();   // a session: no readable token

    private string Out => _out.ToString().ReplaceLineEndings("\n");

    private MessagesVerbs Session(RoutedApi api) => Verbs(api, NoToken, (_out, _error));

    public static TheoryData<string[], string, string> JsonReads() => new()
    {
        { ["status", "--json"], "/sindri/messages/status", Body(new GetMessagesStatusResponse("poll", "Waiting for the first read", LastRead: null, 0, [], RateLimit: null)) },
        { ["list", "unread", "--json"], "/sindri/messages/lists/unread", Body(new ListMessageRowsResponse(MessageList.Unread, [Row], 1, Next: null)) },
        { ["conversations", "--json"], "/sindri/messages/conversations", Body(new ListConversationsResponse([new ConversationListRow(Harbor, ConversationKind.Channel, "harbor", Starred: false, Unread: 1)])) },
        { ["thread", Harbor, Root, "--json"], "/sindri/messages/threads/" + Harbor + "/" + Root, Body(new GetMessageThreadResponse(AdaRoot, [KimReply], Row)) },
        { ["show", Harbor, "--thread", Root, "--json"], "/sindri/messages/threads/" + Harbor + "/" + Root, Body(new GetMessageThreadResponse(AdaRoot, [], Row: null)) },
        { ["search", "fare", "--json"], "/sindri/messages/search", Body(new SearchMessagesResponse([AdaRoot], Limited: false)) },
    };

    [Theory, Trait("Lane", "unit")]
    [MemberData(nameof(JsonReads))]
    public async Task Json_prints_the_route_body_as_received(string[] args, string path, string body)
    {
        var api = new RoutedApi().OnRaw(path, HttpStatusCode.OK, body);

        var code = await Verbs(api, InMemoryHumanTokenStore.WithToken(), (_out, _error)).Run(args, Token);

        Assert.Equal((0, path), (code, Assert.Single(api.Calls).Path));
        Assert.Equal(JsonNode.Parse(body)!.ToJsonString(), JsonNode.Parse(Out)!.ToJsonString());
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Session_list_prints_keys_kinds_and_counts_and_no_text_even_when_the_body_holds_some()
    {
        var api = new RoutedApi().On("/sindri/messages/lists/needs-reply", HttpStatusCode.OK, new ListMessageRowsResponse(MessageList.NeedsReply, [Row], 1, Next: null));

        var code = await Session(api).Run(["list", "needs-reply"], Token);

        Assert.Equal(0, code);
        Assert.Equal("session", Assert.Single(api.Calls).Headers[SindriHeaders.Caller]);
        Assert.Equal($"needs-reply: 1 of 1 row\n  {Key}  channel  question  newest {CliMessagesVerbsTests.Reply}\n", Out);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Session_thread_prints_ts_author_ids_and_reply_counts_only()
    {
        var api = new RoutedApi().On($"/sindri/messages/threads/{Harbor}/{Root}", HttpStatusCode.OK, new GetMessageThreadResponse(AdaRoot, [KimReply], Row: null));

        var code = await Session(api).Run(["thread", Harbor, Root], Token);

        Assert.Equal(0, code);
        Assert.Equal($"thread {Harbor} {Root}: the root and 1 reply\n  {Root}  U0ADA  1 reply\n  {CliMessagesVerbsTests.Reply}  U0KIM\n", Out);
    }

    [Fact, Trait("Lane", "unit")]
    public async Task Session_conversations_prints_no_names()
    {
        var api = new RoutedApi().On("/sindri/messages/conversations", HttpStatusCode.OK,
            new ListConversationsResponse([new ConversationListRow("D0SAM", ConversationKind.Dm, "Sam", Starred: true, Unread: 2)]));

        var code = await Session(api).Run(["conversations"], Token);

        Assert.Equal((0, "  D0SAM  dm  starred  2 unread\n"), (code, Out));
    }

    [Theory, Trait("Lane", "unit")]
    [InlineData("show", Harbor)]
    [InlineData("show", Harbor, "--thread", Root)]
    [InlineData("search", "fare")]
    public async Task Session_show_and_search_are_refused_with_auth_002_exit_1_and_call_nothing(params string[] args)
    {
        var api = new RoutedApi();

        var code = await Session(api).Run(args, Token);

        Assert.Equal((1, 0, string.Empty), (code, api.Calls.Count, Out));
        Assert.StartsWith("SND-AUTH-002 ", _error.ToString(), StringComparison.Ordinal);
    }
}
