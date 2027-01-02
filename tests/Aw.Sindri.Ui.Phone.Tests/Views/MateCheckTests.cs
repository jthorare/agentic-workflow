using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media.TextFormatting;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Contracts.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Chat;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The waiting page of the Mate (issue 6138): it shows that it looks, and at iOS's largest text every button can be reached.</summary>
[Trait("Lane", "integration")]
public sealed class MateCheckTests
{
    // iOS's largest text size draws body text at 53 points where the default is 17
    private const double Largest = 53d / 17;

    public static MatrixTheoryData<string, double, bool> Pages => new(["slow", "waiting"], [1, Largest], [false, true]);

    [Theory]
    [MemberData(nameof(Pages))]
    public Task Every_button_can_be_reached_and_no_word_breaks(string page, double text, bool open) => OnUi(text, () =>
    {
        using var shown = Show(page, open);

        var button = Assert.Single(shown.View.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && (string.Equals(b.Content as string, "Try again", StringComparison.Ordinal) || string.Equals(b.Content as string, "Check again", StringComparison.Ordinal)));
        button.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        var top = button.TranslatePoint(default, shown.Window)!.Value.Y;
        var area = button.FindAncestorOfType<ScrollViewer>();
        var (first, last) = area is null ? (0d, shown.View.TranslatePoint(new Point(0, shown.View.Bounds.Height), shown.Window)!.Value.Y) : (area.TranslatePoint(default, shown.Window)!.Value.Y, area.TranslatePoint(new Point(0, area.Bounds.Height), shown.Window)!.Value.Y);
        Assert.True(top >= first - 0.5 && top + button.Bounds.Height <= last + 0.5 && last <= shown.Window.Height, string.Create(CultureInfo.InvariantCulture, $"the button is at {(int)top}, the page from {(int)first} to {(int)last}"));
        Assert.All(shown.View.GetVisualDescendants().OfType<TextBlock>().Where(static t => t.IsEffectivelyVisible && !string.IsNullOrEmpty(t.Text)), static t => Whole(t.Text!, t.TextLayout.TextLines));
    });

    [Fact]
    public Task A_tap_on_Check_again_shows_the_loading_bar_and_turns_the_button_off() => OnUi(1, () =>
    {
        using var shown = Show("waiting", open: false);
        shown.Hold();

        var button = Assert.Single(shown.View.GetVisualDescendants().OfType<Button>(), static b => b.IsEffectivelyVisible && string.Equals(b.Content as string, "Check again", StringComparison.Ordinal));
        button.Command!.Execute(button.CommandParameter);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(("Checking…", false), (button.Content as string, button.IsEffectivelyEnabled));
        _ = Assert.Single(shown.View.GetVisualDescendants().OfType<ProgressBar>(), static b => b.IsEffectivelyVisible && b.IsIndeterminate);
        Assert.Contains(shown.View.GetVisualDescendants().OfType<TextBlock>(), static t => t.IsEffectivelyVisible && string.Equals(t.Text, "Checking…", StringComparison.Ordinal));
    });

    private static void Whole(string text, IReadOnlyList<TextLine> lines)
    {
        foreach (var line in lines.SkipLast(1))
        {
            var end = line.FirstTextSourceIndex + line.Length;
            Assert.True(end >= text.Length || char.IsWhiteSpace(text[end - 1]) || char.IsWhiteSpace(text[end]) || text[end - 1] is '-' or '/', $"'{text}' breaks after '{text[..end]}'");
        }
    }

    // The app's own screen, with the Mate tab's model swapped for one on a clock the test moves.
    private static Waiting Show(string page, bool open)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make("9h-mate-stopped");
        var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        var waiting = new Waiting(window, view);
        waiting.Start(page);
        return waiting;
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateCheckTests).Assembly).Dispatch(
        () =>
        {
            var resources = Application.Current!.Resources;
            PhoneTextScale.Apply(resources, text);
            try
            {
                body();
            }
            finally
            {
                PhoneTextScale.Apply(resources, 1);
            }
        },
        TestContext.Current.CancellationToken);

    private sealed class Waiting(Window window, PhoneView view) : IDisposable
    {
        private readonly FakeTimeProvider _clock = new(KnownInstants.Epoch);
        private MateTab? _tab;
        private bool _held;

        internal Window Window { get; } = window;

        internal PhoneView View { get; } = view;

        public void Dispose()
        {
            _tab?.Dispose();
            Window.Close();
        }

        internal void Hold() => _held = true;

        internal void Start(string page)
        {
            static Task<Result<MateStatusView>> Never() => new TaskCompletionSource<Result<MateStatusView>>().Task;

            var tab = _tab = new MateTab(
                new PhoneMateViewModel(
                    _ => _held ? Never() : Task.FromResult<Result<MateStatusView>>(new MateStatusView("stopped", "snd-mate")),
                    static _ => Never(),
                    static _ => Never(),
                    static _ => throw new NotSupportedException("No test here opens the terminal."),
                    _clock),
                new ChatTalk(
                    static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView(Conversation: null, "idle", [])),
                    static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
                    _clock, MateChatWords.Subject), SampleMatePorts.Of(_clock));
            View.GetVisualDescendants().OfType<PhoneMateView>().Single().DataContext = tab;
            tab.Shown(on: true);
            _ = tab.Reload.Run();
            Dispatcher.UIThread.RunJobs();
            tab.Mate.Act.Execute(parameter: null);
            tab.Mate.Confirm.Execute(parameter: null);
            _clock.Advance(TimeSpan.FromSeconds(30));
            Dispatcher.UIThread.RunJobs();
            if (string.Equals(page, "waiting", StringComparison.Ordinal))
            {
                tab.Mate.Act.Execute(parameter: null);
                Dispatcher.UIThread.RunJobs();
                _clock.Advance(TimeSpan.FromSeconds(1));
                Dispatcher.UIThread.RunJobs();
            }
        }
    }
}
