using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Terminal;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Mate;

/// <summary>The Mate tab shows the chat, and the terminal over it on the closed phone or beside it on the open one (issue 5668).</summary>
// why: its terminal hands out a real button, which only the headless session's thread may make (#6920)
[Lane(TestLane.Integration)]
public sealed class MateTabTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private int _streams;
    private int _reads;
    private string _state = "running";
    private string _chatState = "idle";
    private TaskCompletionSource<Result<MateMessagesView>>? _unanswered;

    [Fact]
    public Task Each_tab_with_a_terminal_hands_its_buttons_to_the_frame() => OnUi(async () =>
    {
        using var tab = await Open();
        await tab.OpenTerminal.Run();
        using var sheet = new TerminalSheet(() => new Stream(this));
        sheet.Shown(on: true);

        Assert.All<IPhoneTab>([tab, tab.Mate, sheet], static t => Assert.IsType<Button>(t.Tools));
    });

    [Fact]
    public Task The_chat_comes_first_and_no_terminal_streams_until_a_tap() => OnUi(async () =>
    {
        using var tab = await Open();

        Assert.Equal((true, false, 0), (tab.ShowsChat, tab.ShowsTerminal, _streams));
        await tab.OpenTerminal.Run();
        Assert.Equal((false, true, 1), (tab.ShowsChat, tab.ShowsTerminal, _streams));
        await tab.Back.Run();
        Assert.Equal((true, false, 0), (tab.ShowsChat, tab.ShowsTerminal, _streams));
    });

    [Fact]
    public Task Unfolding_shows_both_and_folding_keeps_which_is_open() => OnUi(async () =>
    {
        using var tab = await Open();
        await tab.OpenTerminal.Run();

        tab.IsWide = true;
        Assert.Equal((true, true, 1), (tab.ShowsChat, tab.ShowsTerminal, _streams));
        tab.IsWide = false;
        Assert.Equal((false, true, 1), (tab.ShowsChat, tab.ShowsTerminal, _streams));
    });

    [Fact]
    public Task Closing_the_phone_while_typing_to_the_Mate_keeps_the_box_and_opening_brings_the_terminal_back() => OnUi(async () =>
    {
        using var tab = await Open();
        var view = new PhoneMateView { DataContext = tab };
        var window = new Window { Width = 866, Height = 669, Content = view };
        window.Show();
        await tab.OpenTerminal.Run();
        Dispatcher.UIThread.RunJobs();
        var box = view.GetVisualDescendants().OfType<TextBox>()
            .Single(static b => b.IsEffectivelyVisible && string.Equals(AutomationProperties.GetName(b), "Message Mate", StringComparison.Ordinal));
        Assert.True(box.Focus());
        Dispatcher.UIThread.RunJobs();

        window.Width = 381;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((true, false, true), (tab.ShowsChat, tab.ShowsTerminal, tab.OffersTerminal));
        Assert.Equal((true, 0), (box.IsFocused, _streams));

        window.Width = 866;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal((true, true, 1), (tab.ShowsChat, tab.ShowsTerminal, _streams));
        window.Close();
    });

    [Fact]
    public Task The_chat_isnt_read_under_the_terminal_or_off_the_screen() => OnUi(async () =>
    {
        using var tab = await Open();
        await tab.OpenTerminal.Run();
        var reads = _reads;
        await Pass(30);
        Assert.Equal(reads, _reads);

        await tab.Back.Run();
        Assert.True(_reads > reads);
        tab.Shown(on: false);
        reads = _reads;
        await Pass(30);
        Assert.Equal((reads, 0), (_reads, _streams));
    });

    [Theory]
    [InlineData("stopped")]
    [InlineData("stale")]
    public Task A_mate_that_stops_takes_no_text_and_its_terminal_goes(string state) => OnUi(async () =>
    {
        using var tab = await Open();
        await tab.OpenTerminal.Run();
        _state = state;
        await tab.Reload.Run();

        Assert.Equal((true, false, true, 0), (tab.ShowsChat, tab.ShowsTerminal, tab.Chat.IsOff, _streams));
    });

    [Fact]
    public Task An_open_terminal_closes_when_the_computers_frame_goes() => OnUi(async () =>
    {
        using var tab = await Open();
        await tab.OpenTerminal.Run();
        var home = new HomeViewModel(
            new Computer(ComputerId.Create("studio").Value, "studio-mac", "studio-mac.local", "dev"),
            static () => Task.CompletedTask,
            static () => { },
            _ => [new PhonePage("Mate", tab, static () => new object())]);
        home.Follow(LinkState.Connected(7415));
        Assert.Equal(1, _streams);

        home.Drop();
        Assert.Equal(0, _streams);
    });

    [Theory]
    [InlineData("working")]
    [InlineData("asking")]
    public Task A_Mate_that_is_not_seen_live_is_not_said_to_work_or_ask(string state) => OnUi(async () =>
    {
        _chatState = state;
        using var tab = await Open();
        Assert.True(tab.Chat.IsWorking || tab.Chat.IsAsking);

        tab.Shown(on: false);
        Assert.Equal((false, false), (tab.Chat.IsWorking, tab.Chat.IsAsking));

        // back again, and the first read hasn't answered
        _unanswered = new();
        tab.Shown(on: true);
        Assert.Equal((false, false), (tab.Chat.IsWorking, tab.Chat.IsAsking));
    });

    [Theory]
    [InlineData("working")]
    [InlineData("asking")]
    public Task A_failed_read_takes_back_that_the_Mate_works_and_keeps_that_it_asks(string state) => OnUi(async () =>
    {
        _chatState = state;
        using var tab = await Open();
        await tab.OpenTerminal.Run();
        _unanswered = new();
        _unanswered.SetResult(new ErrorDefinition("SND-UI-002", ErrorKind.Unavailable, "no").With("the reason"));

        // back to the chat reads at once
        await tab.Back.Run();

        Assert.Equal((false, string.Equals(state, "asking", StringComparison.Ordinal)), (tab.Chat.IsWorking, tab.Chat.IsAsking));
    });

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateTabTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);

    private async Task<MateTab> Open()
    {
        Task<Result<MateStatusView>> Status(CancellationToken _) => Task.FromResult<Result<MateStatusView>>(new MateStatusView(_state, "snd-mate"));
        var tab = new MateTab(
            new PhoneMateViewModel(Status, Status, Status, _ => new Stream(this), _clock),
            new ChatTalk(
                (_, _, _) =>
                {
                    _reads++;
                    return _unanswered?.Task ?? Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", _chatState, []));
                },
                static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
                _clock, MateChatWords.Subject));
        tab.Shown(on: true);
        await tab.Reload.Run();
        return tab;
    }

    private async Task Pass(int seconds)
    {
        _clock.Advance(TimeSpan.FromSeconds(seconds));
        await Task.Yield();
    }

    private sealed class Stream : IWallTerminal
    {
        private readonly MateTabTests _owner;

        internal Stream(MateTabTests owner)
        {
            _owner = owner;
            _owner._streams++;
        }

        public Control View => null!;   // why: nothing is drawn here

        public Control? TakeTools() => new Button();

        public void Dispose() => _owner._streams--;
    }
}
