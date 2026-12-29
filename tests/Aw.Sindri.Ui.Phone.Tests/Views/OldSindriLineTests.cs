using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Headless;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.iOS.Host.Fixtures;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>Each line that asks to update Sindri on the computer shows whole as its page opens, without scrolling.</summary>
[Trait("Lane", "integration")]
public sealed class OldSindriLineTests
{
    // iOS's largest text size draws body text at 53 points where the default is 17
    private const double Largest = 53d / 17;

    private static readonly Dictionary<string, string> _lines = new(StringComparer.Ordinal)
    {
        ["9o-start-update"] = "Update Sindri on the computer to start agents from here.",
        ["12l-session-not-open"] = "Update Sindri on the computer to chat from here. Use the terminal.",
        ["9w-mate-update"] = "Update Sindri on the computer to use the Mate from here.",
        ["9x-mate-chat-update"] = "Update Sindri on the computer to chat from here.",
    };

    public static MatrixTheoryData<string, bool, double> Pages => new(_lines.Keys, [false, true], [1, Largest]);

    [Theory]
    [MemberData(nameof(Pages))]
    public Task The_line_shows_whole_without_scrolling(string fixture, bool open, double text) => OnUi(text, () =>
    {
        // the Duo without the 85 on the right that iOS keeps for the time and the battery
        var view = new PhoneView();
        view.Slot.Content = PhoneFixtures.Make(fixture);
        var window = new Window { Width = open ? 866 : 381, Height = open ? 669 : 678, Content = view };
        window.Show();
        Dispatcher.UIThread.RunJobs();
        view.Fit(new Thickness(0, 0, 0, 34), 0);
        Dispatcher.UIThread.RunJobs();

        var line = Assert.Single(
            window.GetVisualDescendants().OfType<TextBlock>(),
            t => t.IsEffectivelyVisible && string.Equals(t.Text, _lines[fixture], StringComparison.Ordinal));

        Assert.Equal(TextTrimming.None, line.TextTrimming);
        Assert.True(line.TextLayout.Width <= line.Bounds.Width + 0.5 && line.TextLayout.Height <= line.Bounds.Height + 0.5, $"the line is cut: {line.Bounds}");
        var area = Area(line, window);
        var seen = line.GetVisualAncestors().OfType<Control>().Where(static c => c.ClipToBounds)
            .Aggregate(new Rect(window.ClientSize), (left, c) => left.Intersect(Area(c, window)));
        Assert.True(
            area.Height > 0 && seen.Inflate(0.5).Contains(area),
            string.Create(CultureInfo.InvariantCulture, $"the line is at {area}, and only {seen} of its page shows"));
        window.Close();
    });

    private static Rect Area(Control control, Window window) => new(control.TranslatePoint(default, window)!.Value, control.Bounds.Size);

    private static Task OnUi(double text, Action body) => HeadlessUnitTestSession.GetOrStartForAssembly(typeof(OldSindriLineTests).Assembly).Dispatch(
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
