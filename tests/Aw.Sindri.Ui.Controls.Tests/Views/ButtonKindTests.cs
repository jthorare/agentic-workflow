using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Kernel.Testing;
using Aw.Sindri.Ui.Theme;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Controls.Tests.Views;

/// <summary>The three kinds of button (#6076): each in each state, at the normal and the largest text, and the busy one.</summary>
[Lane(TestLane.Integration)]
public sealed class ButtonKindTests
{
    private static Task<T> OnUi<T>(Func<T> body) =>
        HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ButtonKindTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);

    private static Color Fill(Button button) =>
        ((ISolidColorBrush)button.GetVisualDescendants().OfType<Border>().First(b => string.Equals(b.Name, "PART_Face", StringComparison.Ordinal)).Background!).Color;

    private static Color Ink(Button button) =>
        ((ISolidColorBrush)button.GetVisualDescendants().OfType<TextBlock>().First().Foreground!).Color;

    private static (Window Window, T Button) Show<T>(T button, string kind)
        where T : Button
    {
        button.Classes.Add(kind);
        button.HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Left;
        button.VerticalAlignment = Avalonia.Layout.VerticalAlignment.Top;
        var window = new Window { Content = button, Width = 400, Height = 200 };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, button);
    }

    [Theory]
    [InlineData("main", 1.0, "#5e6ad2", "#535fc6", "#4c57be", "#ffffff")]
    [InlineData("main", 1.3, "#5e6ad2", "#535fc6", "#4c57be", "#ffffff")]
    [InlineData("plain", 1.0, "#001c1d20", "#222326", "#2c2d30", "#f7f8f8")]
    [InlineData("plain", 1.3, "#001c1d20", "#222326", "#2c2d30", "#f7f8f8")]
    [InlineData("icon", 1.0, "#001c1d20", "#222326", "#2c2d30", "#8a8f98")]
    [InlineData("icon", 1.3, "#001c1d20", "#222326", "#2c2d30", "#8a8f98")]
    public async Task Each_kind_has_its_look_in_each_state_and_text_size(string kind, double scale, string rest, string hover, string pressed, string ink) =>
        await OnUi(() =>
        {
            var resources = Application.Current!.Resources;
            TextScale.Apply(resources, scale);
            try
            {
                var (window, button) = Show(new Button { Content = "Save" }, kind);
                var pseudo = (IPseudoClasses)button.Classes;
                var label = button.GetVisualDescendants().OfType<TextBlock>().First();

                Assert.True(button.Bounds.Height >= 28, string.Create(CultureInfo.InvariantCulture, $"{kind} is {button.Bounds.Height} high"));
                Assert.True(button.Bounds.Height >= label.Bounds.Height + 2, "the words are cut");
                Assert.Equal(Color.Parse(rest), Fill(button));
                Assert.Equal(Color.Parse(ink), Ink(button));
                pseudo.Set(":pointerover", value: true);
                Assert.Equal(Color.Parse(hover), Fill(button));
                Assert.All(button.GetVisualDescendants().OfType<ContentPresenter>(), presenter => Assert.Null(presenter.Background));
                pseudo.Set(":pressed", value: true);
                Assert.Equal(Color.Parse(pressed), Fill(button));
                pseudo.Set(":pressed", value: false);
                pseudo.Set(":pointerover", value: false);
                button.IsEnabled = false;
                Assert.Equal(Color.Parse("#74787f"), Ink(button));
                button.IsEnabled = true;
                Assert.True(button.Focus(NavigationMethod.Tab));
                Assert.NotNull(button.FocusAdorner);
                window.Close();
                return true;
            }
            finally
            {
                TextScale.Apply(resources, 1.0);
            }
        });

    [Theory]
    [InlineData("main")]
    [InlineData("plain")]
    [InlineData("icon")]
    public async Task A_busy_button_keeps_its_width_and_its_words(string kind) => await OnUi(() =>
    {
        var (window, button) = Show(new BusyButton { Content = "Save" }, kind);
        var width = button.Bounds.Width;
        var words = button.GetVisualDescendants().OfType<TextBlock>().First();
        var x = words.TranslatePoint(default, button);

        button.IsBusy = true;
        window.UpdateLayout();

        Assert.Equal(width, button.Bounds.Width);
        var spinner = button.GetVisualDescendants().OfType<Control>().Single(c => string.Equals(c.Name, "PART_Spinner", StringComparison.Ordinal));
        Assert.True(Math.Abs(words.TranslatePoint(default, button)!.Value.X - x!.Value.X) <= 3, "the words jump");
        if (!string.Equals(kind, "icon", StringComparison.Ordinal))
        {
            Assert.True(spinner.TranslatePoint(default, button)!.Value.X + spinner.Bounds.Width < words.TranslatePoint(default, button)!.Value.X, "the spinner touches the words");
        }
        Assert.Equal("Save", words.Text);
        Assert.True(spinner.IsVisible);
        Assert.Equal("busy", AutomationProperties.GetItemStatus(button));
        window.Close();
        return true;
    });

    [Fact]
    public async Task A_busy_button_takes_no_second_press() => await OnUi(() =>
    {
        var presses = 0;
        var (window, button) = Show(new BusyButton { Content = "Save" }, "main");
        button.Click += (_, _) =>
        {
            presses++;
            button.IsBusy = true;
        };
        Assert.True(button.Focus(NavigationMethod.Tab));

        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);
        window.KeyPressQwerty(PhysicalKey.Enter, RawInputModifiers.None);

        Assert.Equal(1, presses);
        Assert.True(button.IsFocused);
        window.Close();
        return true;
    });

    [Fact]
    public async Task A_key_hint_is_written_after_the_words() => await OnUi(() =>
    {
        var button = new Button { Content = "Send" };
        BusyButton.SetKeyHint(button, "Enter");
        var (window, _) = Show(button, "main");

        var keys = button.GetVisualDescendants().OfType<TextBlock>().Single(t => string.Equals(t.Name, "PART_Keys", StringComparison.Ordinal));

        Assert.True(keys.IsVisible);
        Assert.Equal("Enter", keys.Text);
        window.Close();
        return true;
    });
}
