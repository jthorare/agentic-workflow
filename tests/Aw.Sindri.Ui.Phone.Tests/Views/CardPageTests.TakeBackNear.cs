using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>"Take back" says what it does, and what came of it, at the reply that was tapped.</content>
public sealed partial class CardPageTests
{
    private const string CancelRoute = "POST /sindri/agents/wake/cancel";
    private const string ThreeWaiting = """{"card":{"version":1},"replies":[],"reply":{"availability":"unavailable","waiting":[{"replyId":"a","note":"Waiting.","text":"Rebase on main first","from":"owner"},{"replyId":"b","note":"Waiting.","text":"Run every test of the order export again","from":"owner"},{"replyId":"c","note":"Waiting.","text":"Then fix the red check","from":"owner"}]}}""";

    // why: iOS's largest text is 53 points where 17 is the default
    private const double LargestText = 53d / 17;

    [Theory]
    [InlineData(Closed, 1, true)]
    [InlineData(Open, 1, true)]
    [InlineData(Closed, LargestText, true)]
    [InlineData(Open, LargestText, true)]
    [InlineData(Closed, 1, false)]
    [InlineData(Closed, LargestText, false)]
    public Task Take_back_and_its_answer_show_at_the_tapped_reply(double width, double text, bool taken) => OnUi(async () =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            _sindri.On("GET /sindri/board-cards/card_1", ThreeWaiting);
            if (taken)
            {
                _sindri.On(CancelRoute, """{"requestId":"a","card":"card_1","outcome":"cancelled","text":"Rebase on main first"}""");
            }

            var window = await Show(width);
            Tap(Rows(window)[0]);
            await _tab.Reading;
            Dispatcher.UIThread.RunJobs();
            var button = Shown<Button>(window).First(static b => string.Equals(b.Content as string, "Take back", StringComparison.Ordinal));
            button.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            var tappedAt = Area(button, window).Top;
            var held = _sindri.Hold(CancelRoute);
            if (!taken)
            {
                _sindri.Drop("GET /sindri/board-cards/card_1");   // why: a read that still lists the row would say that it still waits
            }

            Tap(button);

            // why: no scroll between the tap and the look. The line stands where the finger is, or under it.
            Assert.True(InView(Said(window, CardLabels.TakingBack), window).Top >= tappedAt - 1);

            held.SetResult();
            var answer = taken ? CardLabels.TookBack : CardLabels.TakeBackNoAnswer;
            for (var left = 500; left > 0 && !Shown<TextBlock>(window).Exists(t => string.Equals(t.Text, answer, StringComparison.Ordinal)); left--)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
            }

            Dispatcher.UIThread.RunJobs();
            _ = InView(Said(window, answer), window);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Theory]
    [InlineData(Closed, 1)]
    [InlineData(Open, 1)]
    [InlineData(Closed, LargestText)]
    [InlineData(Open, LargestText)]
    public Task Releasing_and_its_answer_show_where_Yes_release_was_tapped(double width, double text) => OnUi(async () =>
    {
        const string ReleaseRoute = "POST /sindri/boards/cards/card_1/reply/release";

        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, text);
        try
        {
            _sindri.On("GET /sindri/board-cards/card_1", """{"card":{"version":1},"replies":[],"reply":{"availability":"uncertain","pendingReplyId":"6f1c1e0e-0000-4000-8000-000000000001"}}""");
            _sindri.On(ReleaseRoute, """{"replyId":"6f1c1e0e-0000-4000-8000-000000000001","outcome":"released"}""");
            var window = await Show(width);
            Tap(Rows(window)[0]);
            await _tab.Reading;
            Dispatcher.UIThread.RunJobs();
            var release = Button(window, "Release");
            release.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            Tap(release);
            var yes = Button(window, "Yes, release");
            yes.BringIntoView();
            Dispatcher.UIThread.RunJobs();
            var tappedAt = Area(yes, window).Top;
            var held = _sindri.Hold(ReleaseRoute);

            Tap(yes);

            // why: no scroll between the tap and the look
            Assert.True(InView(Said(window, CardLabels.Releasing), window).Top >= tappedAt - 1);

            held.SetResult();
            for (var left = 500; left > 0 && !Shown<TextBlock>(window).Exists(static t => string.Equals(t.Text, CardLabels.Released, StringComparison.Ordinal)); left--)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
                Dispatcher.UIThread.RunJobs();
            }

            Dispatcher.UIThread.RunJobs();
            _ = InView(Said(window, CardLabels.Released), window);
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    // said once: one line on the page holds the words
    private static TextBlock Said(Window window, string words) => Assert.Single(Shown<TextBlock>(window), t => string.Equals(t.Text, words, StringComparison.Ordinal));

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static Rect InView(TextBlock line, Window window)
    {
        var at = Area(line, window);
        var shows = new Rect(0, 0, window.Width, window.Height);
        foreach (var page in line.GetVisualAncestors().OfType<ScrollViewer>())
        {
            shows = shows.Intersect(Area(page, window));
        }

        Assert.True(at.Top >= shows.Top - 0.5 && at.Bottom <= shows.Bottom + 0.5, $"the line stands at {at}, what shows is {shows}");
        return at;
    }
}
