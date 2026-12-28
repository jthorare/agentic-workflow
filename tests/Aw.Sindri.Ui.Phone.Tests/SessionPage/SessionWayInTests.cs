using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.LiveWall;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>The way from the Wall to a session's page, as the app makes both (issue 7040), and what that page keeps on the phone.</summary>
[Lane(TestLane.Integration)]
public sealed class SessionWayInTests : IDisposable
{
    private const string Route = "/sindri/sessions/claude-code/s1/messages";
    private const string Chat = """{"conversation":"a","state":"idle","messages":[],"earlier":false,"more":false,"continues":false,"canSend":true}""";

    private readonly CannedSindri _sindri = new();
    private readonly TempFolder _folder = new();
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<PhonePage> _shown = [];
    private readonly HttpClient _http;

    public SessionWayInTests()
    {
        _http = new HttpClient(_sindri);
    }

    [Fact]
    public Task Typed_text_stays_on_the_phone_for_that_computer_and_session_alone() => OnUi(async () =>
    {
        var first = SessionTab.For(Context("studio"), new WallTarget("claude-code", "s1"));
        first.Chat.Draft = "half a thought";
        first.Dispose();

        using var again = SessionTab.For(Context("studio"), new WallTarget("claude-code", "s1"));
        using var session = SessionTab.For(Context("studio"), new WallTarget("claude-code", "s2"));
        using var agent = SessionTab.For(Context("studio"), new WallTarget("codex", "s1"));
        using var computer = SessionTab.For(Context("laptop"), new WallTarget("claude-code", "s1"));

        Assert.Equal("half a thought", again.Chat.Draft);
        Assert.Equal((string.Empty, string.Empty, string.Empty), (session.Chat.Draft, agent.Chat.Draft, computer.Chat.Draft));
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_message_that_may_have_arrived_is_there_after_the_app_ended() => OnUi(async () =>
    {
        _sindri.On("GET " + Route, Chat);
        var first = SessionTab.For(Context("studio"), new WallTarget("claude-code", "s1"));
        first.Shown(on: true);
        await Until(() => first.Chat.HasChat);
        first.Chat.Draft = "go on";
        await first.Chat.Send.Run();
        first.Dispose();

        using var again = SessionTab.For(Context("studio"), new WallTarget("claude-code", "s1"));

        var bubble = Assert.Single(again.Chat.Lines.OfType<ChatBubble>());
        Assert.Contains("May have arrived", bubble.Caption, StringComparison.Ordinal);
    });

    [Fact]
    public Task Chat_on_a_wall_pane_puts_that_session_s_page_over_the_tabs() => OnUi(async () =>
    {
        _sindri.On("GET /sindri/sessions", """{"sessions":[{"ref":"claude-code/s1","provider":"claude-code","providerLabel":"Claude","id":"s1","idKnown":true,"state":"running","asking":null,"stateSource":"hook","estimated":false,"repo":null,"worktree":null,"host":{"kind":"tmux","label":"tmux","socketKind":null,"attachedClients":0,"terminal":null,"session":null,"pane":null,"socket":null},"lane":null,"launchId":null,"startedAt":null,"since":"2026-01-01T00:00:00Z","focus":{"method":"none","possible":false,"why":null},"title":"Retry the export","pid":null}],"recentlyEnded":[],"problems":[],"counts":{"live":1,"asking":0,"outsideWorkflow":0},"empty":null,"asOf":"2026-01-01T00:00:00Z"}""");
        var tab = PhoneTabs.All.Single(static t => string.Equals(t.Label, "Wall", StringComparison.Ordinal)).Make(Context("studio"));
        var wall = Assert.IsType<PhoneWallViewModel>(tab);
        wall.Show();
        await wall.Refresh(TestContext.Current.CancellationToken);

        await Assert.Single(wall.Panes).Chat!.Run();

        var page = Assert.Single(_shown);
        Assert.Equal("Retry the export", page.Label);
        Assert.IsType<SessionTab>(page.Model).Dispose();
        _ = Assert.IsType<SessionPageView>(page.View());
        wall.Dispose();
    });

    // why: an agent without a transcript that Sindri reads would get a page with its terminal alone
    [Theory]
    [InlineData("codex", true)]
    [InlineData("cursor", false)]
    [InlineData("antigravity", false)]
    public void Only_an_agent_with_a_transcript_offers_a_chat(string provider, bool offers) =>
        Assert.Equal(offers, new WallTarget(provider, "s1").KeepsTalk);

    // why: the chat speaks through the phone, and a page that isn't handed it stays silent
    [Fact]
    public Task The_chats_of_the_app_speak_through_the_phone() => OnUi(() =>
    {
        Action<string> phone = static _ => { };
        var context = Context("studio") with { Announce = phone };

        using var session = SessionTab.For(context, new WallTarget("claude-code", "s1"));
        using var mate = MateTab.For(context);

        Assert.Same(phone, session.Chat.Announce);
        Assert.Same(phone, mate.Chat.Announce);
        return Task.CompletedTask;
    });

    private PhoneTabContext Context(string id)
    {
        var secrets = new InMemoryLinkSecrets(new FakeStepGate());
        var computer = new Computer(ComputerId.Create(id).Value, id, id + ".local", "dev");
        return new PhoneTabContext(computer, RemoteSindri.Client(_http, secrets, computer.Id, _clock), static () => RemoteSindri.Address(1), new FakeAppLock(), secrets, _clock, _shown.Add)
        {
            ChatFolder = _folder.Path,
        };
    }

    private static async Task Until(Func<bool> seen)
    {
        for (var i = 0; i < 500 && !seen(); i++)
        {
            Dispatcher.UIThread.RunJobs();
            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.True(seen(), "it never came");
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SessionWayInTests).Assembly).Dispatch(
        async () =>
        {
            await body().ConfigureAwait(true);
            return true;
        },
        TestContext.Current.CancellationToken);

    public void Dispose()
    {
        _http.Dispose();
        _sindri.Dispose();
        _folder.Dispose();
    }
}
