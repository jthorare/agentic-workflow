using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.RemoteLink.Core;
using Aw.RemoteLink.Testing;
using Aw.Sindri.Ui.Phone.Sindri;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The list never moves under a finger: a row stays where it is while it is touched, and a line that comes up pushes none away.</summary>
[Trait("Lane", "integration")]
public sealed class RowsStayPutTests : IDisposable
{
    private readonly CannedSindri _sindri = new();
    private readonly HttpClient _http;
    private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
    private readonly NeedsYouViewModel _tab;

    public RowsStayPutTests()
    {
        _http = new HttpClient(_sindri);
        var api = RemoteSindri.Client(_http, new InMemoryLinkSecrets(new FakeStepGate()), ComputerId.Create("studio").Value, _clock);
        _tab = new NeedsYouViewModel(api, static () => RemoteSindri.Address(5000), new FakeAppLock(), _clock);
    }

    public void Dispose() => _http.Dispose();

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_finger_on_Approve_answers_that_card_when_the_one_above_goes_meanwhile(bool touch) => OnUi(async () =>
    {
        var window = await Open("DEC-1", "DEC-2");
        var approve = Approve(window, 1);
        var at = Middle(approve, window);

        var finger = touch ? window.TouchBegin(at) : null;
        if (finger is null)
        {
            window.MouseDown(at, MouseButton.Left);
        }

        Assert.True(approve.IsPressed, "the press didn't reach the button");
        Waits.Decisions(_sindri, risky: false, "DEC-2");
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();
        Assert.Equal(at, Middle(approve, window));

        if (finger is null)
        {
            window.MouseUp(at, MouseButton.Left);
        }
        else
        {
            window.TouchEnd(finger, at);
        }

        await Until(() => Sent.Any());
        await Until(() => _tab.Cards.Count == 1);
        Assert.Equal([Waits.Answer("DEC-2")], Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_finger_that_landed_right_after_the_list_moved_answers_nothing_however_late_it_lifts() => OnUi(async () =>
    {
        var window = await Open("DEC-1", "DEC-2");
        Waits.Decisions(_sindri, risky: false, "DEC-2");
        await _tab.Load();
        Dispatcher.UIThread.RunJobs();
        var at = Middle(Approve(window, 0), window);

        _clock.Advance(TimeSpan.FromMilliseconds(400));
        var finger = window.TouchBegin(at);
        _clock.Advance(TimeSpan.FromMilliseconds(200));
        window.TouchEnd(finger, at);
        await Until(() => _tab.Refused.Text is not null);
        Assert.Empty(Sent);

        window.TouchEnd(window.TouchBegin(at), at);
        await Until(() => Sent.Any());
        Assert.Equal([Waits.Answer("DEC-2")], Sent, StringComparer.Ordinal);
        window.Close();
    });

    [Fact]
    public Task A_finger_that_scrolled_lets_the_list_go_again() => OnUi(async () =>
    {
        var window = await Open("DEC-1", "DEC-2", "DEC-3", "DEC-4", "DEC-5", "DEC-6", "DEC-7", "DEC-8");
        var from = new Point(190, 500);
        var finger = window.TouchBegin(from);
        for (var y = 20; y <= 200; y += 20)
        {
            window.TouchMove(finger, from - new Point(0, y));
        }

        window.TouchEnd(finger, from - new Point(0, 200));
        Waits.Decisions(_sindri, risky: false, "DEC-1");
        await _tab.Load();

        await Until(() => _tab.Cards.Count == 1);
        window.Close();
    });

    [Theory]
    [InlineData("the finger slides off")]
    [InlineData("the touch is cancelled")]
    [InlineData("the app leaves with the finger down")]
    public Task A_touch_that_ends_without_a_tap_lets_the_list_go(string end) => OnUi(async () =>
    {
        var window = await Open("DEC-1", "DEC-2");
        IPointer? pointer = null;
        window.AddHandler(InputElement.PointerPressedEvent, (_, e) => pointer = e.Pointer, RoutingStrategies.Tunnel, handledEventsToo: true);
        var at = Middle(Approve(window, 1), window);
        var finger = window.TouchBegin(at);
        Waits.Decisions(_sindri, risky: false, "DEC-2");
        await _tab.Load();
        Assert.Equal(2, _tab.Cards.Count);

        switch (end)
        {
            case "the finger slides off":
                var off = new Point(at.X, 670);
                window.TouchMove(finger, off);
                window.TouchEnd(finger, off);
                break;
            case "the touch is cancelled":
                pointer!.Capture(control: null);
                break;
            default:
                ((IPhoneTab)_tab).Shown(on: false);
                break;
        }

        await Until(() => _tab.Cards.Count == 1);
        Assert.Empty(Sent);
        window.Close();
    });

    [Fact]
    public Task A_reason_or_a_failed_read_pushes_no_row_away() => OnUi(async () =>
    {
        var window = await Open("DEC-1", "DEC-2");
        var at = Middle(Approve(window, 0), window);

        _sindri.Drop(Waits.Rows);
        await _tab.Load();
        _tab.Refused.Text = "It was answered already.";
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(_tab.Problem);
        Assert.Contains(window.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "It was answered already.", StringComparison.Ordinal));
        Assert.Equal(at, Middle(Approve(window, 0), window));
        window.Close();
    });

    private IEnumerable<string> Sent => _sindri.Calls.Where(static c => c.StartsWith("POST ", StringComparison.Ordinal));

    private async Task<Window> Open(params string[] ids)
    {
        Waits.Decisions(_sindri, risky: false, ids);
        await _tab.Load();
        var window = new Window { Width = 381, Height = 678, Content = new NeedsYouView { DataContext = _tab } };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Button Approve(Window window, int card) =>
        window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Approve", StringComparison.Ordinal)).ElementAt(card);

    // Rounded to a hundredth of a point: the same place can come out as 281 and as 281.00000000000006.
    private static Point Middle(Button button, Window window) =>
        button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), window) is { } at ? new Point(Math.Round(at.X, 2, MidpointRounding.AwayFromZero), Math.Round(at.Y, 2, MidpointRounding.AwayFromZero)) : throw new InvalidOperationException("the button isn't in the window");

    private async Task Until(Func<bool> there)
    {
        for (var i = 0; !there(); i++)
        {
            Assert.True(i < 1000, $"it never came; the screen says '{_tab.Refused.Text}' and shows {_tab.Cards.Count} cards");
            await Task.Delay(TimeSpan.FromMilliseconds(5), TimeProvider.System, TestContext.Current.CancellationToken);
            Dispatcher.UIThread.RunJobs();
        }
    }

    private static Task<bool> OnUi(Func<Task> body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(RowsStayPutTests).Assembly).Dispatch(
        async () =>
        {
            await body();
            return true;
        },
        TestContext.Current.CancellationToken);
}
