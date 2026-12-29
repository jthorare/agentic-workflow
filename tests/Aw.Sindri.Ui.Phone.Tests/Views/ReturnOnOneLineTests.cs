using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Tests.Support;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Return in every box of every screen (issue 6147). The iPhone's keyboard closes after it, so a one-line box has to let go of the focus: only a focus change opens the keyboard again.</summary>
[Trait("Lane", "integration")]
public sealed class ReturnOnOneLineTests
{
    // Every screen, on the Duo closed and open. why: one case per screen, because a case holds the one UI thread of this program until it ends, and every
    // other test waits behind it (#7030)
    public static TheoryData<string, int, int> Screens()
    {
        var screens = new TheoryData<string, int, int>();
        foreach (var fixture in PhoneFixtures.Names)
        {
            screens.Add(fixture, 381, 678);
            screens.Add(fixture, 866, 669);
        }

        return screens;
    }

    [Theory]
    [MemberData(nameof(Screens))]
    public Task Return_lets_a_one_line_box_go_keeps_its_text_and_a_tap_takes_it_again(string fixture, int width, int height) => OnUi(() =>
    {
        var wrong = new List<string>();
        var (window, boxes) = Open(fixture, width, height);
        foreach (var box in boxes.Where(static b => !b.AcceptsReturn && !IsTerminal(b)))
        {
            Focus(box);
            window.KeyTextInput("7");
            var typed = box.Text;

            Press(window, RawInputModifiers.None);
            var (let, kept) = (!box.IsFocused, box.Text);
            Tap(window, box);

            if (!let || !box.IsFocused || !string.Equals(typed, kept, StringComparison.Ordinal))
            {
                wrong.Add($"{AutomationProperties.GetName(box)}: let go {let}, tapped {box.IsFocused}, text '{typed}' then '{kept}'");
            }
        }

        window.Close();
        Assert.Empty(wrong);
    });

    // why: the screens' cases are only worth something while the sample screens still show these boxes. The answer to a question is typed on
    // the closed phone only: open, the chosen card stands beside the list, and it takes no typed answer
    [Theory]
    [InlineData("2-add-computer", "Name", 381, 678)]
    [InlineData("2-add-computer", "Host", 381, 678)]
    [InlineData("2-add-computer", "User", 381, 678)]
    [InlineData("2-add-computer", "Port", 381, 678)]
    [InlineData("2-add-computer", "The computer's password", 381, 678)]
    [InlineData("6c-card", "Reply to the agent", 381, 678)]
    [InlineData("2-add-computer", "Name", 866, 669)]
    [InlineData("2-add-computer", "Host", 866, 669)]
    [InlineData("2-add-computer", "User", 866, 669)]
    [InlineData("2-add-computer", "Port", 866, 669)]
    [InlineData("2-add-computer", "The computer's password", 866, 669)]
    [InlineData("6c-card", "Reply to the agent", 866, 669)]
    [InlineData("7b-needs-you-choices", "Your answer", 381, 678)]
    public Task The_sample_screens_still_show_the_box(string fixture, string name, int width, int height) => OnUi(() =>
    {
        var (window, boxes) = Open(fixture, width, height);

        Assert.Contains(boxes, b => !b.AcceptsReturn && (AutomationProperties.GetName(b) ?? string.Empty).StartsWith(name, StringComparison.Ordinal));
        window.Close();
    });

    // The Mate's box sends and stays, and the terminal's box takes Return for the terminal.
    [Theory]
    [InlineData("9-mate", "Message Mate")]
    [InlineData("9c-mate-terminal", "Terminal input")]
    public Task A_box_where_Return_does_something_keeps_the_focus(string fixture, string name) => OnUi(() =>
    {
        var (window, boxes) = Open(fixture);
        var box = boxes.Single(b => string.Equals(AutomationProperties.GetName(b), name, StringComparison.Ordinal));
        Focus(box);

        Press(window, RawInputModifiers.None);

        Assert.True(box.IsFocused);
        window.Close();
    });

    // why: only a hardware keyboard has these, and the person there asked for no such thing
    [Fact]
    public Task Return_with_another_key_held_keeps_the_focus() => OnUi(() =>
    {
        var (window, boxes) = Open("2-add-computer");
        Focus(boxes[0]);

        Press(window, RawInputModifiers.Shift);

        Assert.True(boxes[0].IsFocused);
        window.Close();
    });

    private static bool IsTerminal(TextBox box) => string.Equals(AutomationProperties.GetName(box), "Terminal input", StringComparison.Ordinal);

    private static (Window Window, List<TextBox> Boxes) Open(string fixture, double width = 381, double height = 678)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = width, Height = height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return (window, [.. window.GetVisualDescendants().OfType<TextBox>().Where(static b => b.IsEffectivelyVisible && b.IsEffectivelyEnabled)]);
    }

    private static void Focus(TextBox box)
    {
        _ = box.Focus();
        Dispatcher.UIThread.RunJobs();
        Assert.True(box.IsFocused, AutomationProperties.GetName(box));
    }

    private static void Press(Window window, RawInputModifiers modifiers)
    {
        window.KeyPressQwerty(PhysicalKey.Enter, modifiers);
        Dispatcher.UIThread.RunJobs();
    }

    private static void Tap(Window window, TextBox box)
    {
        box.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        Fingers.Draw(window);
        var middle = box.TranslatePoint(new Point(box.Bounds.Width / 2, box.Bounds.Height / 2), window)!.Value;
        window.MouseDown(middle, MouseButton.Left);
        window.MouseUp(middle, MouseButton.Left);
        Dispatcher.UIThread.RunJobs();
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ReturnOnOneLineTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
