using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>What the page around a chat decides (issue 7040), and what a chat says to a page without a terminal.</summary>
[Trait("Lane", "integration")]
public sealed class ChatHostTests
{
    private static readonly ChatSubject _other = new("Message the builder", "The builder is asking", Working: null, "Waiting for the builder", "No chat here",
        "A new conversation", "Maybe there", "Look at it", "SND-X-001");

    [Fact]
    public Task The_page_decides_the_box_and_the_terminal_button() => OnUi(() =>
    {
        var (window, chat) = Show(new Page(ShowsBox: false, OffersTerminal: true, AskingIsMain: true), "asking");

        var button = Assert.Single(Buttons(window, "Open terminal"));
        Assert.Contains("primary", button.Classes, StringComparer.Ordinal);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsEffectivelyVisible);
        chat.Shown(on: false);
        window.Close();
    });

    [Fact]
    public Task A_page_without_the_button_shows_none_and_keeps_the_box() => OnUi(() =>
    {
        var (window, chat) = Show(new Page(ShowsBox: true, OffersTerminal: false, AskingIsMain: false), "asking");

        Assert.Empty(Buttons(window, "Open terminal"));
        Assert.Contains(window.GetVisualDescendants().OfType<TextBox>(), static b => b.IsEffectivelyVisible);
        chat.Shown(on: false);
        window.Close();
    });

    // why: the session page says that the agent works in its own line, so the chat has no words for it
    [Fact]
    public Task Without_words_for_working_no_empty_line_stands_above_the_messages() => OnUi(() =>
    {
        var (window, chat) = Show(new Page(ShowsBox: true, OffersTerminal: false, AskingIsMain: false), "working");

        Assert.True(chat.IsWorking);
        Assert.DoesNotContain(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.IsNullOrEmpty(t.Text));
        chat.Shown(on: false);
        window.Close();
    });

    [Fact]
    public async Task Without_a_terminal_no_words_send_you_to_one()
    {
        var chat = new ChatTalk(
            static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [])),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            new StillClock(),
            _other with { HasTerminal = false });
        chat.Shown(on: true);
        chat.Draft = "/clear";

        await chat.Send.Run();

        Assert.DoesNotContain("terminal", chat.Note, StringComparison.Ordinal);
        Assert.False(chat.NeedsTerminal);
        Assert.DoesNotContain("terminal", chat.Subject.Older, StringComparison.Ordinal);
        Assert.DoesNotContain("terminal", chat.Subject.NoHelp, StringComparison.Ordinal);
        chat.Shown(on: false);
    }

    private static (Window Window, ChatTalk Chat) Show(Page page, string state)
    {
        var chat = new ChatTalk(
            (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", state, [])),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            new StillClock(),
            _other);
        chat.Shown(on: true);
        var window = new Window { Width = 381, Height = 600, Content = new ChatView { DataContext = chat, Host = page } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, chat);
    }

    private static List<Button> Buttons(Window window, string says) =>
        [.. window.GetVisualDescendants().OfType<Button>().Where(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, says, StringComparison.Ordinal))];

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ChatHostTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);

    private sealed record Page(bool ShowsBox, bool OffersTerminal, bool AskingIsMain) : IChatHost
    {
        public event PropertyChangedEventHandler? PropertyChanged
        {
            add { }
            remove { }
        }

        public bool ChatMayScroll => false;

        public string? ChatLeads => null;

        public PhoneCommand OpenTerminal { get; } = new(static () => { });
    }
}
