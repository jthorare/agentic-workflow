using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A screen reader reads a chat in the order the eye does: the question and a refusal stand under the talk.</summary>
[Trait("Lane", "integration")]
public sealed class ReadingOrderTests
{
    [Fact]
    public Task What_stands_below_is_read_after_and_what_leads_the_page_is_read_first() => OnUi(() =>
    {
        var first = new Border { Height = 100 };
        var rest = new Border();
        var last = new Border { Height = 50 };
        var page = new FirstThenRest { FirstBelow = true, ReadsAsSeen = true, Children = { first, rest, last } };
        var window = Show(new PageScroll { Content = page });
        Assert.Equal([rest, first, last], Read(page));

        // a question that leaves the talk no room leads the page, and stands on top
        first.Height = 600;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([first, rest, last], Read(page));

        first.Height = 100;
        Dispatcher.UIThread.RunJobs();
        Assert.Equal([rest, first, last], Read(page));
        window.Close();
        return Task.CompletedTask;
    });

    // why: only the reading changes. The parts stand where they did
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task The_layout_is_the_same_however_it_is_read(bool asSeen) => OnUi(() =>
    {
        var first = new Border { Height = 100 };
        var rest = new Border();
        var last = new Border { Height = 50 };
        var page = new FirstThenRest { FirstBelow = true, ReadsAsSeen = asSeen, Children = { first, rest, last } };
        var window = Show(new PageScroll { Content = page });

        Assert.Equal((450d, 0d, 550d), (first.Bounds.Y, rest.Bounds.Y, last.Bounds.Y));
        Assert.Equal((100d, 450d, 50d), (first.Bounds.Height, rest.Bounds.Height, last.Bounds.Height));
        window.Close();
        return Task.CompletedTask;
    });

    [Fact]
    public Task A_chat_reads_the_talk_before_what_stands_under_it() => OnUi(() =>
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make("12c-session-asks"));
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = Show(view);
        var chat = Assert.Single(window.GetVisualDescendants().OfType<ChatView>(), static c => c.IsEffectivelyVisible);
        var page = Assert.Single(chat.GetVisualDescendants().OfType<FirstThenRest>());
        var (first, rest) = (page.Children[0], page.Children[1]);
        Assert.True(first.Bounds.Y > rest.Bounds.Y, "the first part no longer stands under the talk");

        var read = Read(page);

        Assert.True(read.IndexOf(rest) < read.IndexOf(first), "the talk is read after what stands under it");
        window.Close();
        return Task.CompletedTask;
    });

    private static List<Control> Read(Control page) =>
        [.. ControlAutomationPeer.CreatePeerForElement(page).GetChildren().Cast<ControlAutomationPeer>().Select(static p => p.Owner)];

    private static Window Show(Control content)
    {
        var window = new Window { Width = 381, Height = 600, Content = content };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Task OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ReadingOrderTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
