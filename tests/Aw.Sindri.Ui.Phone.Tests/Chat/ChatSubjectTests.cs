using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.iOS.Host.Fixtures;

namespace Aw.Sindri.Ui.Phone.Tests.Chat;

/// <summary>The chat takes what names the other side from outside (issue 7040): another one than the Mate reads as itself.</summary>
[Trait("Lane", "integration")]
public sealed class ChatSubjectTests
{
    private static readonly ChatSubject _other = new("Message the builder", "The builder is asking", "The builder works…", "Waiting for the builder", "No chat here",
        "A new conversation", "Maybe there", "Look at it", "SND-X-001");

    [Fact]
    public Task The_words_of_the_other_side_are_the_ones_on_the_screen() => OnUi(() =>
    {
        var chat = new ChatTalk(
            (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "asking", [])),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
            new StillClock(),
            _other);
        chat.Shown(on: true);
        var window = new Window { Width = 381, Height = 600, Content = new ChatView { DataContext = chat } };
        window.Show();
        Dispatcher.UIThread.RunJobs();

        var said = window.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible).Select(static t => t.Text ?? string.Empty).ToList();
        var box = window.GetVisualDescendants().OfType<TextBox>().Single();

        Assert.Contains(_other.Asks, said, StringComparer.Ordinal);
        Assert.Equal(_other.Box, box.PlaceholderText);
        Assert.Equal(_other.Box, AutomationProperties.GetName(box));
        Assert.DoesNotContain(said, static text => text.Contains("Mate", StringComparison.Ordinal));
        chat.Shown(on: false);
        window.Close();
    });

    // why: the words for this come from outside, and the colour must still follow
    [Fact]
    public async Task A_message_nobody_can_tell_about_is_marked_as_doubtful()
    {
        var chat = new ChatTalk(
            static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView("a", "idle", [])),
            static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "uncertain")),
            new StillClock(),
            _other);
        chat.Shown(on: true);
        chat.Draft = "go on";

        await chat.Send.Run();

        var bubble = Assert.Single(chat.Lines.OfType<ChatBubble>());
        Assert.True(bubble.IsDoubtful);
        Assert.EndsWith(_other.LookThere, bubble.Caption, StringComparison.Ordinal);
        chat.Shown(on: false);
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ChatSubjectTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
