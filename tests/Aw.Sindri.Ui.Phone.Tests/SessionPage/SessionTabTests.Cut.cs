using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.Phone.SessionPage;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.SessionPage;

/// <content>Over the box and under it, one line at a time: a warning is worth more than the note that the text was cut.</content>
public sealed partial class SessionTabTests
{
    private const string CutWords = "The text was cut at 4,000 characters.";

    [Fact]
    public Task A_failed_message_takes_the_place_of_the_cut_line() => OnUi(async () =>
    {
        _computer.Held = new TaskCompletionSource<Result<MateMessageResult>>();
        var page = Page();
        page.Chat.Draft = "go on";
        var sending = page.Chat.Send.Run();
        var window = Open(page);
        await PasteTooMuch(window);
        Assert.True(Shows(window, CutWords));

        _computer.Held.SetResult(new Error("SND-MATE-013", ErrorKind.Conflict, "the box holds another text"));
        await sending;
        Dispatcher.UIThread.RunJobs();

        Assert.Equal("1 message failed", page.BoxLine);
        Assert.True(Shows(window, page.BoxLine));
        Assert.False(Shows(window, CutWords));

        _computer.Held = null;
        await page.Chat.Lines.OfType<ChatBubble>().Last().Retry.Run();
        Dispatcher.UIThread.RunJobs();

        Assert.True(Shows(window, CutWords));
        window.Close();
    });

    [Fact]
    public Task A_lost_link_takes_the_place_of_the_cut_line() => OnUi(async () =>
    {
        var page = Page();
        var window = Open(page);
        await PasteTooMuch(window);
        Assert.True(Shows(window, CutWords));

        page.Shown(on: false);
        Dispatcher.UIThread.RunJobs();

        Assert.StartsWith("Away", page.BoxLine, StringComparison.Ordinal);
        Assert.True(Shows(window, page.BoxLine));
        Assert.False(Shows(window, CutWords));

        page.Shown(on: true);
        Dispatcher.UIThread.RunJobs();

        Assert.True(Shows(window, CutWords));
        window.Close();
    });

    // the session's page on the closed phone
    private static Window Open(SessionTab page)
    {
        var view = new PhoneView();
        view.Slot.Content = new SessionPageView { DataContext = page };
        var window = new Window { Width = 381, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static async Task PasteTooMuch(Window window)
    {
        var box = window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible && string.Equals(b.Name, "Message", StringComparison.Ordinal));
        await window.Clipboard!.SetTextAsync(new string('x', 4001));
        box.Paste();
        Dispatcher.UIThread.RunJobs();
    }

    private static bool Shows(Window window, string? words) =>
        window.GetVisualDescendants().OfType<TextBlock>().Any(t => t.IsEffectivelyVisible && string.Equals(t.Text, words, StringComparison.Ordinal));
}
