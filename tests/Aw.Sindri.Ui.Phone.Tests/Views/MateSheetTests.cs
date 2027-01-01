using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Mate;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The Mate's sheet on the real page: its button, its way out, the keyboard and a fold.</summary>
[Trait("Lane", "integration")]
public sealed class MateSheetTests
{
    private const double Keyboard = 0.4;

    public static MatrixTheoryData<double, double> Sizes => new([375, 381, 585, 866], [1, 1.5]);

    [Theory]
    [MemberData(nameof(Sizes))]
    public Task The_row_has_the_terminal_and_the_model_and_the_restart_moves_to_the_sheet(double width, double text) => OnUi(text, () =>
    {
        var (window, _) = Open("9-mate", width);
        var trigger = Trigger(window);
        Assert.Equal("opus-5-6, Mate orchestrator", AutomationProperties.GetName(trigger));
        Assert.DoesNotContain(Buttons(window), static b => Equals(b.Content, "Restart"));
        var (model, terminal) = (Area(trigger, window), Area(Assert.Single(Buttons(window), static b => Equals(b.Content, "Terminal")), window));
        Assert.Equal(terminal.Top, model.Top);
        Assert.InRange(model.Right, 0, width);

        Click(trigger);

        Assert.True(Sheet(window).IsEffectivelyVisible);
        Assert.Equal(MatePage.Menu, Tab(window).Orchestrator.Page);
        FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"mate-sheet-{width}-{text * 10}"));
        window.Close();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task Close_and_Escape_give_the_focus_back_to_the_button(bool escape) => OnUi(1, () =>
    {
        var (window, _) = Open("9-mate", 381);
        Click(Trigger(window));
        if (escape)
        {
            window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        }
        else
        {
            Click(In(window, "Close"));
        }

        Dispatcher.UIThread.RunJobs();
        Assert.Equal((false, MatePage.None), (Sheet(window).IsVisible, Tab(window).Orchestrator.Page));
        Assert.Same(Trigger(window), window.FocusManager?.GetFocusedElement());
        window.Close();
    });

    [Theory]
    [InlineData(381, 678, 1)]
    [InlineData(381, 678, 1.5)]
    [InlineData(866, 669, 1)]
    [InlineData(866, 669, 1.5)]
    public Task Save_and_the_text_stay_above_the_keyboard(double width, double height, double text) => OnUi(text, () =>
    {
        var (window, view) = Open("9x-mate-instructions", width, height);
        var box = Words(window);
        Assert.True(box.Focus());
        view.Fit(default, height * Keyboard);
        Dispatcher.UIThread.RunJobs();
        box.Text += "\nAsk first.";
        box.CaretIndex = box.Text.Length;
        Dispatcher.UIThread.RunJobs();

        var save = In(window, "Save");
        Assert.True(save.IsEffectivelyEnabled);
        Assert.InRange(Area(save, window).Bottom, 0, height * (1 - Keyboard));
        Assert.InRange(Area(box, window).Top, 0, Area(save, window).Top - 44);
        window.Close();
    });

    // why: seen on the Duo: the tab bar paints over the safe area, and a strip of it showed beside the sheet
    [Fact]
    public Task The_sheet_covers_the_tab_bar_to_the_screens_edges_and_its_words_stay_inside_them() => OnUi(1, () =>
    {
        var (window, view) = Open("9w-mate-orchestrator-sheet", 466);
        view.Fit(new Thickness(0, 0, 85, 34), 0);
        Dispatcher.UIThread.RunJobs();

        Assert.Equal(new Rect(0, 0, 466, 678), Area(Sheet(window), window));
        Assert.InRange(Area(In(window, "Close"), window).Right, 0, 466 - 85);
        window.Close();
    });

    [Theory]
    [InlineData(1)]
    [InlineData(1.5)]
    public Task A_fold_keeps_the_page_and_what_is_typed(double text) => OnUi(text, () =>
    {
        var (window, _) = Open("9x-mate-instructions", 381);
        Words(window).Text = "Half a thought";
        foreach (var (width, height) in new[] { (866.0, 669.0), (585.0, 951.0), (381.0, 678.0) })
        {
            (window.Width, window.Height) = (width, height);
            Dispatcher.UIThread.RunJobs();
            Assert.Equal("Half a thought", Words(window).Text);
            Assert.InRange(Area(In(window, "Save"), window).Right, 0, width);
            FrameFile.Save(window, string.Create(CultureInfo.InvariantCulture, $"mate-instructions-{width}-{text * 10}"));
        }

        window.Close();
    });

    [Fact]
    public Task Close_with_typed_text_asks_and_the_safe_answer_is_filled() => OnUi(1, () =>
    {
        var (window, _) = Open("9x-mate-instructions", 381);
        Words(window).Text = "Half a thought";
        Click(In(window, "Close"));

        Assert.True(Sheet(window).IsEffectivelyVisible);
        Assert.Contains("primary", In(window, "Keep editing").Classes, StringComparer.Ordinal);
        Assert.Contains("danger", In(window, "Throw away").Classes, StringComparer.Ordinal);
        Click(In(window, "Throw away"));

        Assert.False(Sheet(window).IsVisible);
        window.Close();
    });

    [Fact]
    public Task Another_tab_takes_the_sheet_off_and_the_typed_text_waits() => OnUi(1, () =>
    {
        var (window, view) = Open("9x-mate-instructions", 381);
        Words(window).Text = "Half a thought";

        ((HomeViewModel)view.Slot.Content!).Tab = "Boards";
        Dispatcher.UIThread.RunJobs();

        Assert.False(Sheet(window).IsVisible);
        Assert.Equal("Half a thought", Tab(window).Orchestrator.Instructions.Draft);
        window.Close();
    });

    [Fact]
    public Task The_chips_and_the_news_make_way_for_the_keyboard() => OnUi(1, () =>
    {
        var (window, _) = Open("9y-mate-ask-pending", 381);
        Assert.Contains(Buttons(window), static b => b.Classes.Contains("chip"));
        Assert.Contains(Buttons(window), static b => Equals(b.Content, "2 questions for the Mate"));

        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus());
        Dispatcher.UIThread.RunJobs();

        Assert.DoesNotContain(Buttons(window), static b => b.Classes.Contains("chip") || b.Classes.Contains("news"));
        window.Close();
    });

    private static TextBox Words(Window window) => Sheet(window).GetVisualDescendants().OfType<TextBox>().Single();

    private static ModalSheetHost Sheet(Window window) => Assert.Single(window.GetVisualDescendants().OfType<ModalSheetHost>());

    private static Button In(Window window, string words) => Assert.Single(Sheet(window).GetVisualDescendants().OfType<Button>(), b => b.IsEffectivelyVisible && Equals(b.Content, words));

    private static Button Trigger(Window window) => Assert.Single(Buttons(window), static b => string.Equals(b.Name, "Sheet", StringComparison.Ordinal));

    private static MateTab Tab(Window window) => (MateTab)window.GetVisualDescendants().OfType<PhoneMateView>().Single().DataContext!;

    private static IEnumerable<Button> Buttons(Window window) => window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible);

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static void Click(Button button)
    {
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        if (button.Command is { } command)
        {
            command.Execute(button.CommandParameter);
        }

        Dispatcher.UIThread.RunJobs();
    }

    private static (Window Window, PhoneView View) Open(string fixture, double width, double height = 678)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, view);
    }

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(MateSheetTests).Assembly).Dispatch(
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
}
