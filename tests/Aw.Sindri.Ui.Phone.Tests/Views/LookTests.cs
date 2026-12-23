using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Where the approved mockups put things.</summary>
[Trait("Lane", "integration")]
public sealed class LookTests
{
    [Theory]
    [InlineData(390, true)]
    [InlineData(200, false)]
    public Task Two_answers_sit_side_by_side_when_both_fit_and_the_safe_one_is_first(double width, bool sideBySide) => OnUi(() =>
    {
        var window = Open("7-needs-you", width);
        var answers = window.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && (string.Equals(AutomationProperties.GetName(b), "Decline", StringComparison.Ordinal) || string.Equals(AutomationProperties.GetName(b), "Approve", StringComparison.Ordinal))).ToList();
        Assert.Equal(["Decline", "Approve"], answers.Select(static b => AutomationProperties.GetName(b)), StringComparer.Ordinal);
        var (first, second) = (answers[0].TranslatePoint(default, window)!.Value, answers[1].TranslatePoint(default, window)!.Value);
        Assert.Equal(sideBySide, Math.Abs(first.Y - second.Y) < 0.5);
        Assert.True(sideBySide ? first.X < second.X : first.Y < second.Y);
        window.Close();
    });

    [Fact]
    public Task The_count_at_a_tab_is_a_badge_on_its_icon() => OnUi(static () =>
    {
        var window = Open("7-needs-you", 390);
        var badge = window.GetVisualDescendants().OfType<Border>().Single(static b => b.IsEffectivelyVisible && b.Classes.Contains("badge"));
        var tab = badge.FindAncestorOfType<Button>()!;
        var icon = tab.GetVisualDescendants().OfType<Control>().Single(static c => c.Classes.Contains("tab-icon"));
        var (at, under) = (badge.TranslatePoint(default, window)!.Value, icon.TranslatePoint(default, window)!.Value);
        Assert.True(new Rect(at, badge.Bounds.Size).Intersects(new Rect(under, icon.Bounds.Size)));
        window.Close();
    });

    private static Window Open(string name, double width)
    {
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(name);
        var window = new Window { Width = width, Height = 844, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        return window;
    }

    private static Task OnUi(Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(LookTests).Assembly).Dispatch(body, TestContext.Current.CancellationToken);
}
