using System.Globalization;
using System.Net;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>Both chats over Sindri's own answers (issue 7128): a retry that the computer refuses says nothing of the try before it, so the text keeps its id.</summary>
[Lane(TestLane.Unit)]
public sealed class ChatRefusedRetryTests : IDisposable
{
    private const string MatePost = "POST /sindri/mate/messages";
    private const string SessionPost = "POST /sindri/sessions/claude-code/s1/messages";

    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly SindriApiClient _api;

    public ChatRefusedRetryTests()
    {
        _http = new HttpClient(_sindri);
        _api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
    }

    // why: 503 with a receipts code is the computer's own store that can't be read
    [Theory]
    [InlineData(true, HttpStatusCode.Unauthorized, "SND-REMOTE-001")]
    [InlineData(true, HttpStatusCode.Forbidden, "SND-AUTH-002")]
    [InlineData(true, HttpStatusCode.ServiceUnavailable, "SND-REMOTE-009")]
    [InlineData(true, HttpStatusCode.ServiceUnavailable, "SND-MATE-013")]
    [InlineData(false, HttpStatusCode.Unauthorized, "SND-REMOTE-001")]
    [InlineData(false, HttpStatusCode.Forbidden, "SND-AUTH-002")]
    [InlineData(false, HttpStatusCode.ServiceUnavailable, "SND-REMOTE-009")]
    [InlineData(false, HttpStatusCode.ServiceUnavailable, "SND-CHAT-005")]
    public void A_refused_retry_keeps_the_text_and_its_id(bool mate, HttpStatusCode status, string code) => UiPump.Run(async () =>
    {
        var (chat, route) = mate ? (Mate(), MatePost) : (Session(), SessionPost);
        chat.Shown(on: true);
        chat.Draft = "push it";
        // why: a route without an answer drops the connection, so nobody knows whether this one arrived
        await chat.Send.Run();
        var bubble = chat.Lines.OfType<ChatBubble>().Last();
        _sindri.On(route, $$"""{"title":"{{code}}","status":{{((int)status).ToString(CultureInfo.InvariantCulture)}},"detail":"refused this time"}""", status);

        await bubble.Retry.Run();

        Assert.Equal((string.Empty, true), (chat.Draft, bubble.CanRetry));
        Assert.EndsWith(chat.Subject.Lost, bubble.Caption, StringComparison.Ordinal);
        Assert.Contains("refused this time", chat.Note, StringComparison.Ordinal);
        await bubble.Retry.Run();
        Assert.Equal(3, _sindri.Sent.Count);
        _ = Assert.Single(_sindri.Sent.Distinct(StringComparer.Ordinal));
        chat.Shown(on: false);
    });

    private ChatTalk Mate() => Talk((body, cancellationToken) => _api.MessageMate(RemoteSindri.Address(5000), body, cancellationToken), MateChatWords.Subject);

    private ChatTalk Session() =>
        Talk(new RemoteSessionSource(_api, static () => RemoteSindri.Address(5000), new WallTarget("claude-code", "s1")).Send, SessionWords.Subject);

    private ChatTalk Talk(Func<MateMessageBody, CancellationToken, Task<Result<MateMessageResult>>> send, ChatSubject subject) =>
        new(static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [])), send, _clock, subject);

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
    }
}
