using Avalonia.Controls;
using Avalonia.Threading;
using Aw.Kernel;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Tests.SessionPage;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <content>What the frame of a connected computer tells the Mate tab and a session page of a lost link, a tab left and an app left.</content>
public sealed partial class ChatAnnounceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_link_that_drops_and_returns_says_once_what_came(bool sheet) => OnUi(async () =>
    {
        var (home, window, session) = await Framed(sheet);
        home.Follow(LinkState.Reconnecting(1));
        Arrive(session, "Done.", "Pushed.");
        Read(2);
        Assert.Empty(_said);

        home.Follow(LinkState.Connected(7415));
        Read(3);

        Assert.Equal(["2 new messages. Pushed."], _said);
        window.Close();
        home.Drop();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_tab_left_while_the_link_is_down_does_not_say_what_came(bool backBeforeTheLink) => OnUi(async () =>
    {
        var (home, window, session) = await Framed(sheet: false);
        home.Follow(LinkState.Reconnecting(1));
        home.Tab = "Elsewhere";
        Arrive(session, "Done.", "Pushed.");
        if (backBeforeTheLink)
        {
            home.Tab = "Mate";
        }

        home.Follow(LinkState.Connected(7415));
        home.Tab = "Mate";
        Read(3);
        Assert.Empty(_said);
        Arrive(session, "Back.");
        Read(3);

        Assert.Equal(["Mate says: Back."], _said);
        window.Close();
        home.Drop();
    });

    [Theory]
    [InlineData(false, false, "Mate says: Back.")]
    [InlineData(false, true, "Mate says: Back.")]
    [InlineData(true, false, "Claude Code says: Back.")]
    [InlineData(true, true, "Claude Code says: Back.")]
    public Task An_app_that_left_while_the_link_is_down_does_not_say_what_came(bool sheet, bool backBeforeTheLink, string later) => OnUi(async () =>
    {
        var (home, window, session) = await Framed(sheet);
        home.Follow(LinkState.Reconnecting(1));
        home.Away(away: true);
        Arrive(session, "Done.", "Pushed.");
        if (backBeforeTheLink)
        {
            home.Away(away: false);
        }

        home.Follow(LinkState.Connected(7415));
        home.Away(away: false);
        Read(3);
        Assert.Empty(_said);
        Arrive(session, "Back.");
        Read(3);

        Assert.Equal([later], _said);
        window.Close();
        home.Drop();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task A_terminal_opened_while_the_link_is_down_forgets_what_came(bool sheet) => OnUi(async () =>
    {
        var (home, window, session) = await Framed(sheet);
        var model = sheet ? home.Sheet!.Model : home.Pages[0].Model;
        var (terminal, back) = model is MateTab mate ? (mate.OpenTerminal, mate.Back) : (((SessionTab)model).OpenTerminal, ((SessionTab)model).Back);
        home.Follow(LinkState.Reconnecting(1));
        Arrive(session, "Done.", "Pushed.");

        await terminal.Run();
        await back.Run();
        home.Follow(LinkState.Connected(7415));
        Read(3);

        Assert.Empty(_said);
        window.Close();
        home.Drop();
    });

    // The Mate tab of a connected computer, or a session page over its tabs, with its view on the screen and its first read done.
    private async Task<(HomeViewModel Home, Window Window, FakeSession? Session)> Framed(bool sheet)
    {
        var mate = MateOfTheTalk();
        Action<PhonePage>? show = null;
        var home = new HomeViewModel(
            PhoneRig.Studio,
            static () => Task.CompletedTask,
            static () => { },
            open =>
            {
                show = open;
                return [new PhonePage("Mate", mate, static () => new object()), new PhonePage("Elsewhere", new Elsewhere(), static () => new object())];
            },
            banner: new AwayBanner(clock: _clock));

        if (!sheet)
        {
            var tabWindow = Show(new PhoneMateView { DataContext = mate });
            home.Follow(LinkState.Connected(7415));
            await mate.Reload.Run();
            Dispatcher.UIThread.RunJobs();
            return (home, tabWindow, null);
        }

        var session = new FakeSession();
        var page = new SessionTab(new WallTarget("claude-code", "s1"), session, session.Open, session, _clock);
        page.Chat.Announce = _said.Add;
        var window = Show(new SessionPageView { DataContext = page });
        home.Follow(LinkState.Connected(7415));
        show!(new PhonePage("s1", page, static () => new object()));
        Dispatcher.UIThread.RunJobs();
        return (home, window, session);
    }

    // why: its Mate runs and its terminal stays closed, so only the chat reads
    private MateTab MateOfTheTalk()
    {
        static Task<Result<MateStatusView>> Running(CancellationToken stop) => Task.FromResult<Result<MateStatusView>>(new MateStatusView("running", "snd-mate"));
        var chat = new ChatTalk(
            (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [.. _talk])),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            _clock,
            MateChatWords.Subject)
        {
            Announce = _said.Add,
        };
        return new MateTab(new PhoneMateViewModel(Running, Running, Running, static _ => throw new NotSupportedException(), _clock), chat);
    }

    private void Arrive(FakeSession? session, params string[] texts)
    {
        foreach (var text in texts)
        {
            _talk.Add(Mate(_talk.Count + 1, text));
        }

        session?.Now = FakeSession.View("idle", [.. _talk]);
    }

    private sealed class Elsewhere : ObservableObject, IPhoneTab
    {
        public PhoneCommand Reload { get; } = new(static () => Task.CompletedTask);
    }
}
