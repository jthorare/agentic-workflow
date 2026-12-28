using System.Net;
using System.Text.Json;
using Aw.Kernel.Testing;
using Aw.Sindri.Core.Control;
using Aw.Sindri.Core.Events;
using Aw.Sindri.Core.Ledger;
using Aw.Sindri.Core.Mate;
using Aw.Sindri.Core.Sessions;
using Aw.Sindri.Testing.Mate;
using Aw.Sindri.Tests.Callers;
using Aw.Sindri.Tests.SessionChat;
using Microsoft.Extensions.DependencyInjection;

namespace Aw.Sindri.Tests.Remote;

/// <summary>
/// The chat with any session through the real host's remote port (issue 7040): a paired device reads and writes it until it is revoked, and nothing it is answered
/// says where anything is on this computer. The terminal, the transcript and the sessions are fakes: nothing here types anywhere.
/// </summary>
[Lane(TestLane.Integration)]
public sealed class RemoteSessionChatTests : IAsyncLifetime
{
    private const string Route = "/sindri/sessions/claude-code/" + SessionChatWorld.Session + "/messages";

    private readonly FakeSessionTyping _typing = new();
    private readonly FakeMateTranscript _transcript = new();
    private readonly Sessions _sessions = new();
    private readonly RemoteHost _host;

    public RemoteSessionChatTests()
    {
        _transcript.Lines[SessionChatWorld.Session] = [new(7, Yours: false, KnownInstants.Epoch, "private words")];
        _host = new RemoteHost
        {
            More = services => _ = services.AddSingleton<ISessionTyping>(_typing).AddSingleton<IMateTranscript>(_transcript).AddSingleton<ISessionSnapshot>(_sessions),
        };
    }

    private static CancellationToken Token => TestContext.Current.CancellationToken;

    private string Receipts => Path.Combine(_host.App.Services.GetRequiredService<ISindriHome>().Path, "sessions", "messages.json");

    public async ValueTask InitializeAsync()
    {
        await _host.InitializeAsync();
        Assert.Equal(HttpStatusCode.OK, (await _host.On()).Status);
    }

    public ValueTask DisposeAsync() => _host.DisposeAsync();

    [Fact]
    public async Task A_paired_device_reads_and_writes_once_learns_no_place_of_this_computer_and_is_named_in_the_ledger()
    {
        var (id, credential) = await _host.Device();

        var read = await Read(credential);
        var sent = await Send(credential, Body(1));
        var again = await Send(credential, Body(1));

        Assert.Equal((HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK), (read.Status, sent.Status, again.Status));
        using var shown = JsonDocument.Parse(read.Body);
        Assert.Equal(["canSend", "continues", "conversation", "earlier", "messages", "more", "state"], Names(shown.RootElement), StringComparer.Ordinal);
        Assert.Equal(["at", "cut", "from", "seq", "text"], Names(Assert.Single(shown.RootElement.GetProperty("messages").EnumerateArray())), StringComparer.Ordinal);
        using var answer = JsonDocument.Parse(sent.Body);
        Assert.Equal(["id", "outcome"], Names(answer.RootElement), StringComparer.Ordinal);
        Assert.Equal(sent.Body, again.Body);
        Assert.Equal([(SessionChatWorld.Tmux, "hello")], _typing.Typed);
        NoPlace(read.Body + sent.Body);
        var events = (await _host.App.Services.GetRequiredService<ILedgerStore>().ReadAfter(0, 500, Token)).Value;
        var handled = events.Where(static e => string.Equals(e.Envelope.Type, EventTypes.CommandHandled, StringComparison.Ordinal)).ToList();
        Assert.Equal(2, handled.Count(e => string.Equals(e.Envelope.Actor, "remote:" + id.Value, StringComparison.Ordinal)));
    }

    [Fact]
    public async Task A_closed_route_is_refused_with_a_list_that_names_the_mate_and_the_chats()
    {
        var (_, credential) = await _host.Device();
        using var request = new HttpRequestMessage(HttpMethod.Get, "/sindri/profile");
        request.Headers.Add("Authorization", "Bearer " + credential);

        using var answer = await _host.Remote.SendAsync(request, Token);

        Assert.Contains("the Mate and the chat with agents", await answer.Content.ReadAsStringAsync(Token), StringComparison.Ordinal);
    }

    [Fact]
    public async Task After_a_revoke_the_device_neither_reads_nor_sends()
    {
        var (id, credential) = await _host.Device();
        Assert.Equal(HttpStatusCode.OK, (await Read(credential)).Status);
        Assert.Equal(HttpStatusCode.OK, (await _host.Revoke(id)).Status);

        var read = await Read(credential);
        var sent = await Send(credential, Body(1));

        Assert.Equal((HttpStatusCode.Unauthorized, HttpStatusCode.Unauthorized), (read.Status, sent.Status));
        Assert.DoesNotContain("private words", read.Body, StringComparison.Ordinal);
        Assert.Empty(_typing.Typed);
    }

    // why: these sentences are all a phone can be told; none of them names a folder of this computer, a socket or a command that signs in
    [Theory]
    [InlineData(MateSend.Asking, "SND-CHAT-003", "nothing was typed (fix: answer in its terminal)")]
    [InlineData(MateSend.Draft, "SND-CHAT-008", "A draft stands in the agent's input box. Send or clear it in its terminal, then send your message again.")]
    [InlineData(MateSend.NoLetters, "SND-CHAT-009", "The agent's prompt reads letters as commands (vim keys) and did not go back to text. In its terminal press i (after Escape when it shows VISUAL), then send your message again.")]
    [InlineData(MateSend.Unreadable, "SND-CHAT-007", "Nothing was sent. Try again.")]
    [InlineData(MateSend.Refused, "SND-CHAT-001", "its terminal takes no input, or the agent was just replaced; nothing was typed (fix: try again)")]
    public async Task What_the_terminal_says_reaches_the_phone_without_a_place(MateSend outcome, string code, string said)
    {
        _typing.Answer = outcome;
        var (_, credential) = await _host.Device();

        Says(await Send(credential, Body(1)), code, said);
    }

    [Fact]
    public async Task Every_other_refusal_of_a_message_reaches_the_phone_without_a_place()
    {
        var (_, credential) = await _host.Device();
        const string shape = "a message needs a lower-case UUID version 7, the conversation, and one line of 1 to 4000 characters without control characters";

        Says(await Send(credential, Body(1, text: "/clear")), "SND-CLI-003", "commands that start with / or ! only work in the terminal; nothing was typed");
        Says(await Send(credential, Body(1, text: "two\nlines")), "SND-CLI-003", shape);
        Says(await Send(credential, Body(1, text: "? why")), "SND-CLI-003", "a ? at the start opens Claude Code's help; nothing was typed (fix: start with a word)");
        Says(await Send(credential, Body(1, conversation: new string('0', 32))), "SND-CHAT-002", "this message was written for the conversation before; nothing was typed");
        Assert.Equal(HttpStatusCode.OK, (await Send(credential, Body(2))).Status);
        Says(await Send(credential, Body(2, text: "other words")), "SND-CHAT-004", "this id was used for another message; nothing was typed");
        _typing.Holds = static (_, _) => false;
        Says(await Send(credential, Body(3)), "SND-CHAT-001", "it has ended, has no chat, or runs outside Sindri's own tmux server; nothing was typed (fix: use its terminal)");
    }

    [Fact]
    public async Task Every_refusal_of_a_read_reaches_the_phone_without_a_place()
    {
        var (_, credential) = await _host.Device();
        var here = "&conversation=" + SessionChatWorld.Conversation();

        Says(await Read(credential, "?before=5"), "SND-CLI-003", "'before' needs 'conversation' and comes without 'after'");
        Says(await Read(credential, "?before=999" + here), "SND-CHAT-006", "ask again without 'before'");
        Says(await Read(credential, "?before=7&conversation=" + new string('0', 32)), "SND-CHAT-002", "ask again without 'before'");
        Says(await _host.Remote.Ask(CallerRequests.Get(Route.Replace(SessionChatWorld.Session, SessionChatWorld.Other, StringComparison.Ordinal), RemoteHost.Bearer(credential))), "SND-SESSION-404", "no live session has that ref");
        _sessions.Current = new SessionSnapshot([], [], [new SessionProblem("processes", "SND-SESSION-002", "x") { Reason = UnavailableReason.ProcUnreadable }], KnownInstants.Epoch);
        Says(await Read(credential), "SND-SESSION-002", "proc-unreadable");
    }

    [Theory]
    [InlineData(true, "sessions/messages.json in Sindri's home is damaged, so Sindri can't tell what it typed before; nothing was typed (fix, on the computer: look at the agents' terminals, then move that file away)")]
    [InlineData(false, "sessions/messages.json in Sindri's home can't be read or written; nothing was typed (fix, on the computer: check the file's rights and the free disk space)")]
    public async Task Receipts_that_cant_be_used_are_named_without_a_place(bool damaged, string said)
    {
        _ = Directory.CreateDirectory(damaged ? Path.GetDirectoryName(Receipts)! : Receipts);   // why: a path under a home has a folder
        if (damaged)
        {
            await File.WriteAllTextAsync(Receipts, "x", Token);
        }

        var (_, credential) = await _host.Device();

        Says(await Send(credential, Body(1)), "SND-CHAT-005", said);
    }

    private static string Body(int id, string text = "hello", string? conversation = null) =>
        JsonSerializer.Serialize(new { id = SessionChatWorld.Id(id), text, conversation = conversation ?? SessionChatWorld.Conversation() });

    private static string[] Names(JsonElement element) => [.. element.EnumerateObject().Select(static p => p.Name).Order(StringComparer.Ordinal)];

    private void Says(Answer answer, string code, string said)
    {
        Assert.Equal(code, answer.Code);
        using var problem = JsonDocument.Parse(answer.Body);
        Assert.Equal(said, problem.RootElement.GetProperty("detail").GetString());
        NoPlace(answer.Body);
    }

    private void NoPlace(string body)
    {
        Assert.DoesNotContain(_host.App.Services.GetRequiredService<ISindriHome>().Path, body, StringComparison.Ordinal);
        Assert.DoesNotContain("/tmp/", body, StringComparison.Ordinal);
        Assert.DoesNotContain(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), body, StringComparison.Ordinal);
        Assert.DoesNotContain(SessionChatWorld.Tmux, body, StringComparison.Ordinal);
    }

    private Task<Answer> Read(string credential, string query = "") => _host.Remote.Ask(CallerRequests.Get(Route + query, RemoteHost.Bearer(credential)));

    private Task<Answer> Send(string credential, string body) => _host.Remote.Ask(CallerRequests.Post(Route, body, RemoteHost.Bearer(credential)));

    // why: the host's own collector looks at this machine; its passes are dropped
    private sealed class Sessions : ISessionSnapshot
    {
        public SessionSnapshot? Current { get; set; } = new([SessionChatWorld.InTmux()], [], [], KnownInstants.Epoch);

        public void Publish(SessionSnapshot snapshot)
        {
        }
    }
}
