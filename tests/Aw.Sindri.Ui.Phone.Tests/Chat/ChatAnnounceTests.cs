using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.Tests.SessionPage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>What VoiceOver says when a message of the other side comes while its chat is on the screen.</summary>
[Trait("Lane", "integration")]
public sealed partial class ChatAnnounceTests
{
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly List<string> _said = [];
    private readonly List<MateMessageView> _talk = [Mate(1, "Ready.")];
    private string? _conversation = "a";
    private string _state = "idle";

    [Fact]
    public Task A_new_message_is_said_once_over_ten_reads() => OnUi(() =>
    {
        var (window, chat) = Open();
        Read(10);
        Assert.Empty(_said);

        _talk.Add(Mate(2, "The export works. I ran it twice."));
        Read(10);

        Assert.Equal(["Mate says: The export works."], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Your_own_message_from_the_computer_is_not_said() => OnUi(() =>
    {
        var (window, chat) = Open();

        _talk.Add(new MateMessageView(2, "you", KnownInstants.Epoch, "push it"));
        Read(2);

        Assert.Empty(_said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Several_at_once_are_counted_and_the_last_one_is_said() => OnUi(() =>
    {
        var (window, chat) = Open();

        _talk.AddRange([Mate(2, "One."), Mate(3, "Two."), Mate(4, "Is this done?\nNo.")]);
        Read(2);

        Assert.Equal(["3 new messages. Is this done?"], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_long_first_sentence_is_cut() => OnUi(() =>
    {
        var (window, chat) = Open();
        var endless = string.Concat(Enumerable.Repeat("word ", 100));

        _talk.Add(Mate(2, endless));
        Read(1);

        var said = Assert.Single(_said);
        Assert.StartsWith("Mate says: word word", said, StringComparison.Ordinal);
        Assert.InRange(said.Length, 150, "Mate says: ".Length + 200);
        Close(window, chat);
        return Task.CompletedTask;
    });

    [Fact]
    public Task Further_up_only_that_there_is_a_new_message_is_said() => OnUi(() =>
    {
        _talk.AddRange(Enumerable.Range(2, 25).Select(static i => Mate(i, "a line of the talk")));
        var (window, chat) = Open();
        var scroll = Assert.IsType<ChatView>(window.Content).FindControl<ScrollViewer>("Scroll")!;
        scroll.Offset = default;
        Dispatcher.UIThread.RunJobs();

        _talk.Add(Mate(27, "The export works."));
        Read(3);

        Assert.Equal(["New message"], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    // why: a link that comes back and a page that is opened again both start the reads anew
    [Fact]
    public Task What_came_while_the_chat_was_not_read_is_not_said() => OnUi(() =>
    {
        var (window, chat) = Open();
        chat.Shown(on: false);
        _talk.Add(Mate(2, "While you were away."));

        chat.Shown(on: true);
        Read(3);
        Assert.Empty(_said);
        _talk.Add(Mate(3, "Back again."));
        Read(3);

        Assert.Equal(["Mate says: Back again."], _said);
        Close(window, chat);
        return Task.CompletedTask;
    });

    // why: a send reads at once by starting the reads anew, and its reply must not count as old
    [Fact]
    public Task A_reply_that_comes_with_the_read_after_a_send_is_said() => OnUi(async () =>
    {
        var (window, chat) = Open();
        _talk.AddRange([new MateMessageView(2, "you", KnownInstants.Epoch, "push it"), Mate(3, "Pushed.")]);
        chat.Draft = "push it";

        await chat.Send.Run();
        Read(2);

        Assert.Equal(["Mate says: Pushed."], _said);
        Close(window, chat);
    });

    [Fact]
    public Task A_page_of_older_messages_is_not_said() => OnUi(async () =>
    {
        var chat = new ChatTalk(
            static (after, _, _) => Task.FromResult<Result<MateMessagesView>>(
                new MateMessagesView("a", "idle", after is null ? [.. Enumerable.Range(11, 20).Select(static i => Mate(i, "new"))] : [], Earlier: after is null, Before: 11)),
            static (_, _) => throw new NotSupportedException(),
            _clock,
            MateChatWords.Subject)
        {
            ReadOlder = static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [.. Enumerable.Range(1, 10).Select(static i => Mate(i, "old"))])),
            Announce = _said.Add,
        };
        var window = Show(new ChatView { DataContext = chat });
        chat.Shown(on: true);
        Dispatcher.UIThread.RunJobs();

        _ = await chat.LoadOlder();
        Read(3);

        Assert.Equal(30, chat.Lines.Count);
        Assert.Empty(_said);
        Close(window, chat);
    });

    [Theory]
    [InlineData("claude-code", "Claude Code says: Done.")]
    [InlineData("codex", "Codex says: Done.")]
    public Task A_session_names_its_agent(string provider, string expected) => OnUi(() =>
    {
        var computer = new FakeSession();
        var page = new SessionTab(new WallTarget(provider, "s1"), computer, computer.Open, computer, _clock);
        page.Chat.Announce = _said.Add;
        var window = Show(new SessionPageView { DataContext = page });
        page.Shown(on: true);
        Dispatcher.UIThread.RunJobs();

        computer.Now = FakeSession.View("idle", FakeSession.Said(1, "mate", "Ready."), FakeSession.Said(2, "mate", "Done."));
        Read(1);

        Assert.Equal([expected], _said);
        window.Close();
        page.Dispose();
        return Task.CompletedTask;
    });

    private static MateMessageView Mate(long seq, string text) => new(seq, "mate", KnownInstants.Epoch, text);

    // why: every read answers the whole talk, so only the place read up to keeps a message from being said again
    private (Window Window, ChatTalk Chat) Open()
    {
        var chat = new ChatTalk(
            (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView(_conversation, _state, _conversation is null ? [] : [.. _talk])),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            _clock,
            MateChatWords.Subject)
        {
            Announce = _said.Add,
        };
        var window = Show(new ChatView { DataContext = chat });
        chat.Shown(on: true);
        Dispatcher.UIThread.RunJobs();
        return (window, chat);
    }

    private void Read(int times)
    {
        for (var i = 0; i < times; i++)
        {
            _clock.Advance(TimeSpan.FromSeconds(5));
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static Window Show(Control content)
    {
        var window = new Window { Width = 381, Height = 600, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Close(Window window, ChatTalk chat)
    {
        chat.Shown(on: false);
        window.Close();
    }

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ChatAnnounceTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
