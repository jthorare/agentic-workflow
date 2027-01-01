using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.RemoteLink.Core;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Projects;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.ViewModels.Projects;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The Projects tab on the screen: what a fold, a dropped link and a closed sheet leave as it was.</summary>
[Trait("Lane", "integration")]
public sealed class ProjectsTests
{
    private const double Closed = 381;
    private const double Upright = 585;
    private const double Open = 866;

    [Fact]
    public Task A_fold_and_a_dropped_link_keep_the_project_and_the_notes_being_typed() => OnUi(() =>
    {
        var (window, home, tab) = Show("P3-project-sheet-detail", Closed);
        Press(window, "Edit notes");
        var box = Notes(window);
        Assert.True(box.Focus());
        box.Text = "typed on the closed phone";
        box.CaretIndex = 5;

        foreach (var (width, isSplit) in new[] { (Open, true), (Upright, false), (Open, true), (Closed, false) })
        {
            window.Width = width;
            Dispatcher.UIThread.RunJobs();
            Assert.Equal((isSplit, !isSplit), (tab.Panes.IsSplit, tab.Panes.IsPage));
            Assert.Equal("typed on the closed phone", Notes(window).Text);
            Assert.True(Notes(window).IsFocused);
            Assert.Equal(5, Notes(window).CaretIndex);
        }

        home.Follow(LinkState.Reconnecting(1));
        Dispatcher.UIThread.RunJobs();
        home.Follow(LinkState.Connected(7415));
        Dispatcher.UIThread.RunJobs();
        Assert.Equal("typed on the closed phone", Notes(window).Text);
        window.Close();
    });

    [Fact]
    public Task The_open_phone_gives_the_list_two_parts_of_five() => OnUi(() =>
    {
        var (window, _, _) = Show("P1-projects-needs-me", Open);
        var view = window.GetVisualDescendants().OfType<ProjectsView>().Single();
        Assert.Equal(1.5, view.Side.Bounds.Width / view.ListSide.Bounds.Width, precision: 1);
        window.Close();
    });

    [Fact]
    public Task Back_gives_the_focus_to_the_row_that_was_opened() => OnUi(() =>
    {
        var (window, _, tab) = Show("P1-projects-needs-me", Closed);
        tab.Turn(ProjectView.All);
        Dispatcher.UIThread.RunJobs();
        var row = window.GetVisualDescendants().OfType<Button>().Single(static b => string.Equals((b.DataContext as PhoneProjectRow)?.Id, "prj_2", StringComparison.Ordinal));
        Press(row);
        var view = window.GetVisualDescendants().OfType<ProjectsView>().Single();
        Assert.True(view.BackButton.IsFocused);
        Press(view.BackButton);
        Assert.True(row.IsFocused);
        window.Close();
    });

    [Fact]
    public Task The_add_sheet_keeps_the_focus_inside_and_gives_it_back_when_it_closes() => OnUi(() =>
    {
        var (window, _, tab) = Show("P1-projects-needs-me", Closed);
        Press(window, "Add project");
        var host = window.GetVisualDescendants().OfType<ModalSheetHost>().Single(static h => h.IsVisible);
        for (var i = 0; i < 12; i++)
        {
            window.KeyPress(Key.Tab, RawInputModifiers.None, PhysicalKey.Tab, keySymbol: null);
            Assert.True(host.IsKeyboardFocusWithin);
        }

        // Words that were typed keep it open until the person lets them go.
        tab.Add!.Name = "Move";
        window.KeyPress(Key.Escape, RawInputModifiers.None, PhysicalKey.Escape, keySymbol: null);
        Dispatcher.UIThread.RunJobs();
        Assert.True(host.IsVisible);
        Press(window, "Discard");
        Assert.False(host.IsVisible);
        Assert.Null(tab.Add);
        Assert.True(window.GetVisualDescendants().OfType<ProjectsView>().Single().AddButton.IsFocused);
        window.Close();
    });

    [Theory]
    [InlineData("P3c-project-remove", "Keep it", "Remove")]
    [InlineData("P5b-projects-triage-decline", "Keep in triage", "Decline")]
    [InlineData("P4b-project-add-by-hand", "Keep editing", "Discard")]
    public Task The_safe_answer_comes_first_and_the_other_one_is_red(string fixture, string safe, string other) => OnUi(() =>
    {
        var (window, _, _) = Show(fixture, Closed);
        var (first, second) = (Named(window, safe), Named(window, other));
        Assert.True(first.Classes.Contains("primary") && second.Classes.Contains("danger") && !second.Classes.Contains("primary"));
        Assert.True(first.TranslatePoint(default, window)!.Value.Y + first.Bounds.Height < second.TranslatePoint(default, window)!.Value.Y);
        window.Close();
    });

    [Fact]
    public Task Every_bar_says_its_progress() => OnUi(() =>
    {
        var (window, _, _) = Show("P1-projects-needs-me", Open);
        var bars = window.GetVisualDescendants().OfType<ProgressBar>().Where(static b => b.IsEffectivelyVisible).ToList();
        Assert.Equal(2, bars.Count);
        Assert.All(bars, static b => Assert.Equal("3 of 8 work items done", AutomationProperties.GetName(b)));
        window.Close();
    });

    [Theory]
    [InlineData("P3-project-sheet-detail", "Count the retries")]
    [InlineData("P4-project-add-linear", "Add")]
    public Task What_a_tap_opens_has_the_link_colour(string fixture, string words) => OnUi(() =>
    {
        var (window, _, _) = Show(fixture, Closed);
        var text = window.GetVisualDescendants().OfType<TextBlock>().First(t => string.Equals(t.Text, words, StringComparison.Ordinal));
        Assert.True(window.TryFindResource("Brush.Link", window.ActualThemeVariant, out var link));
        Assert.Equal(((ISolidColorBrush)link!).Color, Assert.IsType<ISolidColorBrush>(text.Foreground, exactMatch: false).Color);
        window.Close();
    });

    private static (Window Window, HomeViewModel Home, ProjectsViewModel Tab) Show(string fixture, double width)
    {
        var home = Assert.IsType<HomeViewModel>(PhoneFixtures.Make(fixture));
        var view = new PhoneView();
        view.Slot.Content = home;
        var window = new Window { Width = width, Height = 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, home, home.Pages.Select(static p => p.Model).OfType<ProjectsViewModel>().Single());
    }

    private static TextBox Notes(Window window) => window.GetVisualDescendants().OfType<TextBox>().Single(static b => string.Equals(b.Name, "NotesBox", StringComparison.Ordinal));

    private static Button Named(Window window, string words) =>
        window.GetVisualDescendants().OfType<Button>().Single(b => b.IsEffectivelyVisible && string.Equals(b.Content as string, words, StringComparison.Ordinal));

    private static void Press(Window window, string words) => Press(Named(window, words));

    private static void Press(Button button)
    {
        button.Command?.Execute(button.CommandParameter);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Dispatcher.UIThread.RunJobs();
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ProjectsTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
