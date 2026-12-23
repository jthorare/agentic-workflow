using System.Globalization;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;
using Aw.Sindri.Ui.Tests.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Every screen at the sizes the owner's iPhone Duo gives it: it draws, it fits, and a finger and a screen reader find every control.</summary>
[Trait("Lane", "integration")]
public sealed class ScreenTests
{
    private const double Finger = 44;
    private const double Column = 600;

    // The Duo's screens in points, without the 85 on the right that iOS keeps for the time and the battery. "narrow" is the smallest iPhone width.
    private static readonly Dictionary<string, Size> _poses = new(StringComparer.Ordinal)
    {
        ["narrow"] = new(375, 667),
        ["duo-closed"] = new(381, 678),
        ["duo-open"] = new(866, 669),
        ["duo-open-upright"] = new(585, 951),
    };

    public static TheoryData<string> Names => [.. PhoneFixtures.Names];

    public static MatrixTheoryData<string, string> Screens => new(PhoneFixtures.Names, _poses.Keys);

    [Theory]
    [MemberData(nameof(Screens))]
    public Task A_screen_fits_the_phone_and_its_controls_are_named_and_big_enough(string name, string pose) => OnUi(() =>
    {
        var window = Open(name, pose);
        Check(window);
        FrameFile.Save(window, $"phone-{pose}-{name}");
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Screens))]
    public Task A_screen_still_fits_with_large_text(string name, string pose) => OnUi(() =>
    {
        // why: the session's app is PhoneApp, set by TestAppBuilder
        var resources = Application.Current!.Resources;
        PhoneTextScale.Apply(resources, 1.5);
        try
        {
            var window = Open(name, pose);
            Check(window);
            FrameFile.Save(window, $"phone-large-{pose}-{name}");
            window.Close();
        }
        finally
        {
            PhoneTextScale.Apply(resources, 1);
        }
    });

    [Theory]
    [InlineData("3-fingerprint", "It matches: trust this computer")]
    [InlineData("3b-fingerprint-changed", "Doesn't match: stop")]
    public Task The_safe_answer_is_the_filled_button_and_comes_first(string name, string first) => OnUi(() =>
    {
        var window = Open(name);
        var answers = window.GetVisualDescendants().OfType<Button>().Where(static b => b is { IsEffectivelyVisible: true, Content: string } && b.FindAncestorOfType<ScrollViewer>() is not null).ToList();
        Assert.Equal(2, answers.Count);
        Assert.Equal(first, answers[0].Content);
        Assert.Equal([true, false], answers.Select(static b => b.Classes.Contains("primary")));
        window.Close();
    });

    [Theory]
    [MemberData(nameof(Names))]
    public Task An_open_duo_shows_a_column_and_only_home_takes_the_whole_width(string name) => OnUi(() =>
    {
        var window = Open(name, "duo-open");
        var screen = window.GetVisualDescendants().OfType<UserControl>().Single(static c => c.FindAncestorOfType<UserControl>() is PhoneView);
        Assert.Equal(screen is HomeView ? _poses["duo-open"].Width : Column, screen.Bounds.Width);
        window.Close();
    });

    [Fact]
    public Task The_safe_area_is_kept_clear_once_by_this_view_and_not_by_avalonia_too() => OnUi(static () =>
        Assert.False(TopLevel.GetAutoSafeAreaPadding(new PhoneView())));

    private static Window Open(string name, string pose = "duo-closed")
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(name);
        var window = new Window { Width = _poses[pose].Width, Height = _poses[pose].Height, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static void Check(Window window)
    {
        var shown = window.GetVisualDescendants().OfType<Control>().Where(static c => c.IsEffectivelyVisible).ToList();
        Assert.Contains(shown, static c => c is TextBlock { Text.Length: > 0 });
        foreach (var text in shown.OfType<TextBlock>().Where(static t => t.TextTrimming == TextTrimming.None))
        {
            Assert.True(text.TextLayout.Width <= text.Bounds.Width + 0.5 && text.TextLayout.Height <= text.Bounds.Height + 0.5, $"'{text.Text}' is cut: it needs {text.TextLayout.Width.ToString(CultureInfo.InvariantCulture)} and has {text.Bounds}");
        }

        foreach (var control in shown.Where(static c => c is Button or TextBox or ToggleSwitch && c.TemplatedParent is null))
        {
            var at = control.TranslatePoint(default, window) ?? default;
            Assert.True(at.X >= 0 && at.X + control.Bounds.Width <= window.Width + 0.5, $"{control} is cut at the side: {at} {control.Bounds}");
            Assert.True(control.Bounds.Height >= Finger || control is ToggleSwitch, string.Create(CultureInfo.InvariantCulture, $"{control} is {control.Bounds.Height} tall"));
            Assert.False(string.IsNullOrWhiteSpace(ControlAutomationPeer.CreatePeerForElement(control).GetName()), $"{control} has no name");
        }
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(ScreenTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
