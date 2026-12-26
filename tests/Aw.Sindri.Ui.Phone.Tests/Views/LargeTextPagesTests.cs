using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Api;
using Aw.Sindri.Ui.Api.Boards;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Microsoft.Extensions.Time.Testing;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The pages at iOS's largest text (issues 6309 and 6440).</summary>
[Trait("Lane", "integration")]
public sealed class LargeTextPagesTests
{
    // iOS's largest text size draws body text at 53 points where the default is 17
    private const double Largest = 53d / 17;
    private const string Typed = "half a sentence";

    public static MatrixTheoryData<string, bool, double> Questions => new(["9b-mate-restart", "9q-mate-start-with-chat"], [false, true], [1, Largest]);

    public static MatrixTheoryData<bool, double> Connecting => new([false, true], [2.8, Largest]);

    public static MatrixTheoryData<bool, double> Poses => new([false, true], [1, Largest]);

    public static MatrixTheoryData<bool, double, double> Changes => new([false, true], [1, Largest], [1, 1.2, Largest]);

    [Theory]
    [MemberData(nameof(Questions))]
    public Task The_message_box_makes_way_for_a_question_and_keeps_what_was_typed(string fixture, bool open, double text) => OnUi(text, () =>
    {
        var (window, _) = Open(PhoneFixtures.Make(fixture), open);

        Assert.DoesNotContain(Shown<TextBox>(window), IsMessage);
        Assert.DoesNotContain(Shown<Button>(window), static b => string.Equals(b.Content as string, "Send", StringComparison.Ordinal));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task What_was_typed_is_there_after_every_way_a_question_ends(bool open, double text) => OnUi(text, () =>
    {
        var down = false;
        var clock = new FakeTimeProvider(KnownInstants.Epoch);
        using var tab = RunningMate(clock, () => down);
        var (window, view) = Open(PhoneFixtures.Make("9-mate"), open);
        view.GetVisualDescendants().OfType<PhoneMateView>().Single().DataContext = tab;
        tab.Shown(on: true);
        Run(() => _ = tab.Reload.Run());
        Box(window).Text = Typed;
        Dispatcher.UIThread.RunJobs();

        AskAndEnd(window, tab, clock, () => tab.Mate.Keep.Execute(parameter: null));
        AskAndEnd(window, tab, clock, () => tab.Mate.Confirm.Execute(parameter: null));
        AskAndEnd(window, tab, clock, () =>
        {
            down = true;
            _ = tab.Reload.Run();
        });
        down = false;
        Run(() => _ = tab.Reload.Run());
        AskAndEnd(window, tab, clock, () =>
        {
            tab.Shown(on: false);
            tab.Shown(on: true);
            tab.Mate.Keep.Execute(parameter: null);
        });
        window.Close();
    });

    // a tab with a Mate that runs, until the link is down
    private static MateTab RunningMate(FakeTimeProvider clock, Func<bool> down)
    {
        Task<Result<MateStatusView>> Status() => Task.FromResult<Result<MateStatusView>>(down() ? SindriUiErrors.Unreachable.With("the link dropped") : new MateStatusView("running", "snd-mate"));
        return new MateTab(
            new PhoneMateViewModel(_ => Status(), _ => Status(), _ => Status(), static _ => throw new NotSupportedException("No test here opens the terminal."), clock),
            new MateChat(
                static (_, _, _) => Task.FromResult<Result<MateMessagesView>>(new MateMessagesView(Conversation: null, "idle", [])),
                static (body, _) => Task.FromResult<Result<MateMessageResult>>(new MateMessageResult(body.Id, "delivered")),
                clock));
    }

    // the question comes, the box makes way, and after the way out the box has the text again
    private static void AskAndEnd(Window window, MateTab tab, FakeTimeProvider clock, Action way)
    {
        clock.Advance(TimeSpan.FromSeconds(1));
        Run(() => tab.Mate.Act.Execute(parameter: null));
        Assert.True(tab.Mate.IsAsking);
        Assert.DoesNotContain(Shown<TextBox>(window), IsMessage);

        Run(way);
        clock.Advance(TimeSpan.FromSeconds(1));
        Dispatcher.UIThread.RunJobs();

        Assert.False(tab.Mate.IsAsking);
        Assert.Equal(Typed, Box(window).Text);
    }

    private static void Run(Action action)
    {
        action();
        Dispatcher.UIThread.RunJobs();
    }

    [Theory]
    [MemberData(nameof(Connecting))]
    public Task Each_step_of_connecting_stays_inside_the_page(bool open, double text) => OnUi(text, () =>
    {
        var (window, _) = Open(PhoneFixtures.Make("4-connecting"), open);

        var steps = Shown<TextBlock>(window).Where(static t => t.DataContext is ConnectStep).ToList();

        Assert.NotEmpty(steps);
        foreach (var step in steps)
        {
            var area = Area(step, window);
            Assert.True(area.Left >= 0 && area.Right <= window.Width + 0.5 && step.TextLayout.Width <= step.Bounds.Width + 0.5, $"'{step.Text}' is at {area}");
        }

        window.Close();
    });

    [Theory]
    [MemberData(nameof(Poses))]
    public Task A_computers_name_does_not_break_inside_a_word(bool open, double text) => OnUi(text, () =>
    {
        const string Name = "Werkstation";
        var list = new ComputersViewModel(static () => { }, static () => { }, static () => { }, static () => { });
        list.Show([new ComputerRow(Name, "dev@192.168.1.20 · connected", PhoneTone.Ok, new PhoneCommand(static () => { }))], "After 5 minutes", setAside: null);
        var (window, _) = Open(list, open);

        var name = Assert.Single(Shown<TextBlock>(window), static t => string.Equals(t.Text, Name, StringComparison.Ordinal));

        _ = Assert.Single(name.TextLayout.TextLines);
        Assert.True(name.TextLayout.Width <= name.Bounds.Width + 0.5, string.Create(CultureInfo.InvariantCulture, $"the name is cut: {name.TextLayout.Width} in {name.Bounds}"));
        Assert.True(name.FontSize >= 13.5 * text, string.Create(CultureInfo.InvariantCulture, $"the name is {name.FontSize} points"));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Changes))]
    public Task A_tabs_name_is_whole_after_the_text_size_changes_while_it_shows(bool open, double from, double to) => OnUi(from, () =>
    {
        var (window, _) = Open(PhoneFixtures.Make("6-home"), open);

        PhoneTextScale.Apply(Application.Current!.Resources, to);
        Dispatcher.UIThread.RunJobs();
        var changed = Labels(window);
        var (fresh, _) = Open(PhoneFixtures.Make("6-home"), open);

        Assert.Equal(Labels(fresh), changed);
        fresh.Close();
        window.Close();
    });

    // iOS changes the size in its Settings app, so the page lies hidden under the cover when the new size arrives
    [Theory]
    [MemberData(nameof(Changes))]
    public Task A_tabs_name_is_whole_after_the_text_size_changes_while_the_app_is_away(bool open, double from, double to) => OnUi(from, () =>
    {
        var (window, view) = Open(PhoneFixtures.Make("6-home"), open);

        view.Cover.Content = new TextBlock();
        Dispatcher.UIThread.RunJobs();
        PhoneTextScale.Apply(Application.Current!.Resources, to);
        Dispatcher.UIThread.RunJobs();
        view.Cover.Content = null;
        Dispatcher.UIThread.RunJobs();
        var changed = Labels(window);
        var (fresh, _) = Open(PhoneFixtures.Make("6-home"), open);

        Assert.Equal(Labels(fresh), changed);
        fresh.Close();
        window.Close();
    });

    private static List<string> Labels(Window window) =>
    [
        .. Shown<TextBlock>(window)
            .Where(static t => t.DataContext is ViewModels.TabItem && t.FindAncestorOfType<Border>()?.Classes.Contains("badge") != true)
            .Select(t => string.Create(CultureInfo.InvariantCulture, $"{t.Text}: {t.FontSize} points, {t.TextLayout.Width:0.#} wide in {Area(t, window)}")),
    ];

    private static bool IsMessage(TextBox box) => string.Equals(AutomationProperties.GetName(box), "Message Mate", StringComparison.Ordinal);

    private static IEnumerable<T> Shown<T>(Window window)
        where T : Control => window.GetVisualDescendants().OfType<T>().Where(static c => c.IsEffectivelyVisible);

    private static TextBox Box(Window window) => Shown<TextBox>(window).Single(IsMessage);

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static (Window Window, PhoneView View) Open(object page, bool open)
    {
        var view = new PhoneView();
        view.Slot.Content = page;
        var (width, height) = open ? (866.0, 669.0) : (381.0, 678.0);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LargeTextPagesTests).Assembly).Dispatch(
        () =>
        {
            // why: the session's app is PhoneApp, set by TestAppBuilder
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
}
