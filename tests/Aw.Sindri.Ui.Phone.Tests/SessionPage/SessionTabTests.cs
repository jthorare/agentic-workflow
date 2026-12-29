using Avalonia.Headless;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Microsoft.Extensions.Time.Testing;
using static Aw.Sindri.Ui.Phone.Tests.SessionPage.FakeSession;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <summary>The page of one agent's session (issue 7040): what shows in each state, and that text that was not sent stays and never leaves by itself.</summary>
[Lane(TestLane.Integration)]
public sealed partial class SessionTabTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly FakeSession _computer = new();

    [Fact]
    public Task Closed_it_is_the_chat_and_the_terminal_is_one_tap_away() => OnUi(async () =>
    {
        var page = Page();

        Assert.True(page is { ShowsChat: true, ShowsTerminal: false, OffersTerminal: true });
        Assert.Equal(0, _computer.Streams);
        page.OpenTerminal.Execute(parameter: null);
        Assert.True(page is { ShowsChat: false, ShowsTerminal: true, OffersChat: true });
        Assert.Equal(1, _computer.Streams);
        page.Back.Execute(parameter: null);
        Assert.True(page is { ShowsChat: true, ShowsTerminal: false });
        Assert.Equal(0, _computer.Streams);
        await Task.CompletedTask;
    });

    [Fact]
    public Task Open_both_stand_side_by_side_without_a_switch() => OnUi(async () =>
    {
        var page = Page();

        page.IsWide = true;

        Assert.True(page is { ShowsChat: true, ShowsTerminal: true, ShowsSwitch: false });
        Assert.Equal(1, _computer.Streams);
        page.Dispose();
        Assert.Equal(0, _computer.Streams);
        await Task.CompletedTask;
    });

    [Theory]
    [InlineData("antigravity")]
    [InlineData("cursor")]
    public Task An_agent_without_a_transcript_is_its_terminal_alone(string provider) => OnUi(async () =>
    {
        var page = Page(provider);

        Assert.True(page is { ShowsChat: false, ShowsTerminal: true, ShowsSwitch: false, Line: null });
        Assert.Equal(0, _computer.Reads);
        await Task.CompletedTask;
    });

    [Fact]
    public Task Before_the_agent_has_started_the_terminal_shows_and_the_chat_comes_by_itself() => OnUi(async () =>
    {
        _computer.Now = NoChat();
        var page = Page();

        Assert.True(page is { ShowsChat: false, ShowsTerminal: true });
        Assert.Equal("The chat comes when the agent has started", page.Line);

        _computer.Now = View("working", Said(1, "mate", "Started."));
        await Pass(5);

        Assert.True(page is { ShowsChat: true, ShowsTerminal: false, Line: null });
        Assert.Equal("Working…", page.BoxLine);
    });

    [Fact]
    public Task A_question_of_the_agent_turns_send_off() => OnUi(async () =>
    {
        _computer.Now = View("asking", Said(1, "mate", "Push?"));
        var page = Page();
        page.Chat.Draft = "yes";

        Assert.False(page.Chat.CanSend);
        Assert.Equal((true, "asks"), (page.OffersTerminal, page.ChatLeads));
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_session_that_takes_no_messages_is_read_only() => OnUi(async () =>
    {
        _computer.Now = new SessionRead(new MateMessagesView("a", "idle", [Said(1, "mate", "Ready.")]), CanSend: false);
        var page = Page();

        Assert.True(page is { ShowsChat: true, ShowsBox: false, ShowsFoot: true, OffersTerminal: true });
        Assert.False(page.Chat.IsOff);
        await Task.CompletedTask;
    });

    [Fact]
    public Task An_ended_session_keeps_its_messages_and_loses_the_box() => OnUi(async () =>
    {
        var page = Page();
        _computer.Now = View("ended");
        await Pass(5);

        Assert.True(page is { ShowsChat: true, ShowsBox: false });
        _ = Assert.Single(page.Chat.Lines);
    });

    [Fact]
    public Task Away_says_from_when_and_dims_the_messages() => OnUi(async () =>
    {
        _clock.SetLocalTimeZone(TimeZoneInfo.Utc);
        var page = Page();

        page.Shown(on: false);

        Assert.True(page.Chat.IsOff);
        Assert.Equal("Away. Last read " + _clock.GetUtcNow().ToString("HH:mm", System.Globalization.CultureInfo.InvariantCulture), page.BoxLine);
        await Task.CompletedTask;
    });

    [Fact]
    public Task A_message_that_waits_for_the_agent_is_counted() => OnUi(async () =>
    {
        _computer.Now = View("working", Said(1, "mate", "On it."));
        var page = Page();
        await Say(page, "then run the tests");

        Assert.Equal("Working… 1 message waits", page.BoxLine);
    });

    [Fact]
    public Task A_refused_text_goes_back_into_the_box_with_the_reason() => OnUi(async () =>
    {
        _computer.Answer = static _ => new Error("SND-MATE-013", ErrorKind.Conflict, "the box holds another text");
        var page = Page();

        await Say(page, "go on");

        Assert.Equal("go on", page.Chat.Draft);
        Assert.Contains("the box holds another text", page.Chat.Note, StringComparison.Ordinal);
        Assert.Equal("1 message wasn't sent", page.BoxLine);
    });

    [Fact]
    public Task A_computer_that_gives_the_phone_no_chat_leaves_the_terminal_and_one_line() => OnUi(async () =>
    {
        _computer.Now = new SessionRead(new MateMessagesView(Conversation: null, "unknown", []), CanSend: false, Closed: "Not from this phone.");

        var page = Page();

        Assert.True(page is { ShowsChat: false, ShowsTerminal: true, OffersChat: false, ShowsSwitch: false });
        Assert.Equal("Not from this phone.", page.Line);
        await Pass(60);
        Assert.Equal("Not from this phone.", page.Line);
    });

    // why: the fake terminal's screen is a control, which only the UI thread of the headless tests may make
    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(SessionTabTests).Assembly).Dispatch(
        async () =>
        {
            await body().ConfigureAwait(true);
            return true;
        },
        TestContext.Current.CancellationToken);

    private static async Task Say(SessionTab page, string text)
    {
        page.Chat.Draft = text;
        await page.Chat.Send.Run();
    }

    [Fact]
    public Task A_page_opened_after_the_link_gave_up_promises_no_chat() => OnUi(async () =>
    {
        var page = new SessionTab(new WallTarget("claude-code", "s1"), _computer, _computer.Open, _computer, _clock);
        Assert.Equal("Loading the chat…", page.Line);

        ((IPhoneTab)page).LinkGaveUp();

        Assert.Equal("Away", page.Line);
        await Task.CompletedTask;
    });

    private SessionTab Page(string provider = "claude-code")
    {
        var page = new SessionTab(new WallTarget(provider, "s1"), _computer, _computer.Open, _computer, _clock);
        page.Shown(on: true);
        return page;
    }

    private async Task Pass(int seconds)
    {
        _clock.Advance(TimeSpan.FromSeconds(seconds));
        await Task.Yield();
        await Task.Yield();
    }
}
