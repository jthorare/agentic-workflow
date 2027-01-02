using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Tests.Support;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <content>The Mate's own buttons on the second row, and large text.</content>
public sealed partial class TitleRowTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task At_the_largest_text_the_computer_goes_under_the_name_on_the_closed_phone(bool open) => OnUi(4, () =>
    {
        var (window, width, _) = Open("6-home", open);
        var chip = Area(Pill(window), window);
        var title = Area(Title(window), window);
        Assert.True(open || chip.Top >= title.Bottom - 0.5, $"the computer is at {chip}, the name at {title}");
        Assert.True(chip.Right <= width && chip.Left >= 0, $"the computer is at {chip}");
        window.Close();
    });

    // why: the open phone's wider buttons are measured once more at the closed width, before the tab gives the narrow ones
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task A_fold_and_back_leaves_the_Mate_s_buttons_where_they_were(double text, bool open) => OnUi(text, () =>
    {
        var (window, width, _) = Open("9-mate", open);
        var (before, head) = (Area(Buttons(window).Single(static b => Equals(b.Content, "Terminal")), window), HeaderOf(window));

        foreach (var next in new[] { open ? 381 : 866, width })
        {
            window.Width = next;
            Dispatcher.UIThread.RunJobs();
        }

        Assert.Equal((before, head), (Area(Buttons(window).Single(static b => Equals(b.Content, "Terminal")), window), HeaderOf(window)));
        window.Close();
    });

    // why: a second tap, meant for "Terminal" again, must find the way back and never "Type" or the computer
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task What_replaces_Terminal_under_the_finger_is_the_way_back(double text, bool open) => WallScreen.OnUi(text, async () =>
    {
        var (window, _, _) = Open("9-mate", open);
        var terminal = Assert.Single(Buttons(window), static b => b.Content as string is { } words && string.Equals(words, "Terminal", StringComparison.Ordinal));
        var spot = Area(terminal, window).Center;
        var top = HeaderOf(window);

        terminal.Command!.Execute(terminal.CommandParameter);
        var back = open ? "Hide terminal" : "Chat";
        for (var i = 0; i < 500; i++)
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            var under = Assert.IsType<Visual>(window.InputHitTest(spot), exactMatch: false).GetSelfAndVisualAncestors().OfType<Button>().FirstOrDefault();
            // why: "Chat" is narrower than "Terminal", so on the closed phone there may be nothing under the finger
            Assert.True(under is null ? !open : string.Equals(under.Content as string, back, StringComparison.Ordinal), $"under the finger: {under?.Content ?? under?.Name}");
            if (Buttons(window).Any(static b => Named(b, "Type")))
            {
                break;
            }

            await Task.Delay(2, TestContext.Current.CancellationToken);
        }

        Assert.Contains(Buttons(window), static b => Named(b, "Type"));
        // why: on the closed phone the terminal covers the chat, and its own buttons take a row over it
        Assert.InRange(HeaderOf(window), top, open ? top : top + (48 * text));
        window.Close();
    });

    // why: "Hide keyboard" takes the row's right end while a message is typed
    [Theory]
    [MemberData(nameof(Sizes))]
    public Task Hide_keyboard_lies_on_nothing_of_the_title_s_row(double text, bool open) => OnUi(text, () =>
    {
        var (window, _, view) = Open("9-mate", open);
        Assert.True(window.GetVisualDescendants().OfType<TextBox>().Single(static b => b.IsEffectivelyVisible).Focus());
        view.Fit(open ? default : new Thickness(0, 0, 85, 0), 270);
        Dispatcher.UIThread.RunJobs();

        var hide = Area(Assert.Single(Buttons(window), static b => string.Equals(AutomationProperties.GetName(b), "Hide keyboard", StringComparison.Ordinal)), window);
        var others = Buttons(window).Where(static b => string.Equals(b.Content as string, "Terminal", StringComparison.Ordinal) || string.Equals(b.Name, "Sheet", StringComparison.Ordinal))
            .Select(b => Area(b, window)).Append(Area(Title(window), window));
        Assert.All(others, other => Assert.False(hide.Intersects(other), $"Hide keyboard at {hide} lies on {other}"));
        window.Close();
    });

    // why: where the computer and the buttons don't fit one row, the buttons keep the second one
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task At_the_largest_text_a_long_name_stands_under_the_Mate_s_buttons(bool open) => OnUi(53d / 17, () =>
    {
        var (window, width, _) = Open("9-mate", open);
        var pill = Pill(window);
        var name = pill.GetVisualDescendants().OfType<TextBlock>().Single();
        name.Text = string.Concat(Enumerable.Repeat("the-build-computer-under-the-desk-in-the-second-office-by-the-window-", 3));
        Dispatcher.UIThread.RunJobs();

        var title = Area(Title(window), window);
        var buttons = Buttons(window).Where(static b => string.Equals(b.Content as string, "Terminal", StringComparison.Ordinal) || string.Equals(b.Name, "Sheet", StringComparison.Ordinal))
            .Select(b => Area(b, window)).ToList();
        Assert.Equal(2, buttons.Count);
        var chip = Area(pill, window);
        Assert.All(buttons, b => Assert.True(b.Top >= title.Bottom - 0.5 && b.Bottom <= chip.Top + 0.5 && b.Right <= width - 15.5, $"a button is at {b}, the name {title}, the computer {chip}"));
        Assert.False(buttons[0].Deflate(0.5).Intersects(buttons[1].Deflate(0.5)), $"the buttons lie on each other: {buttons[0]} and {buttons[1]}");
        Assert.True(chip.Left >= 16 && chip.Right <= width - 15.5, $"the computer is at {chip}");
        Assert.Contains(name.TextLayout.TextLines, static l => l.HasCollapsed);
        window.Close();
    });
}
