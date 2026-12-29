using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Start;
using Aw.Sindri.Ui.Phone.Theme;
using Aw.Sindri.Ui.Phone.Views;

namespace Aw.Sindri.Ui.Phone.Tests.Start;

/// <summary>Where the form says why Start is off, and where the line under Start goes.</summary>
public sealed partial class StartLargeTextTests
{
    public static MatrixTheoryData<bool, double> Ends => new([false, true], [1, Largest]);

    [Theory]
    [MemberData(nameof(Ends))]
    public Task Why_Start_is_off_is_in_sight_and_the_form_keeps_half_the_screen(bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open("9-start", open);
        var start = view.GetVisualDescendants().OfType<StartView>().Single();
        start.DataContext = Form("studio-mac", signedIn: false);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        var page = start.FindControl<ScrollViewer>("Page")!;
        Assert.True(page.Viewport.Height >= window.Height / 2, string.Create(CultureInfo.InvariantCulture, $"the form has {page.Viewport.Height} of {window.Height}"));
        var reason = view.GetVisualDescendants().OfType<TextBlock>().Single(static t => t.IsEffectivelyVisible && string.Equals(t.Text, StartWords.NotSignedIn("Codex"), StringComparison.Ordinal));
        var at = reason.TranslatePoint(default, page)!.Value.Y;
        Assert.True(at >= -0.5 && at + reason.Bounds.Height <= page.Viewport.Height + 0.5, string.Create(CultureInfo.InvariantCulture, $"the reason is at {at}, {reason.Bounds.Height} high, in a page of {page.Viewport.Height}"));
        window.Close();
    });

    // why: moving the reason sets its text anew, which is not a new reason
    [Fact]
    public Task A_change_of_layout_leaves_the_form_scrolled_where_it_was() => OnUi(1, () =>
    {
        var (window, view) = Open("9-start", open: false);
        var start = view.GetVisualDescendants().OfType<StartView>().Single();
        start.DataContext = Form("studio-mac", signedIn: false);
        view.Fit(Edges(open: false), Keyboard(open: false));
        Dispatcher.UIThread.RunJobs();
        var page = start.FindControl<ScrollViewer>("Page")!;
        page.Offset = new Vector(0, 100);
        Dispatcher.UIThread.RunJobs();
        Assert.True(page.Offset.Y > 0, "the form does not scroll");

        PhoneTextScale.Apply(Application.Current!.Resources, Largest);
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();

        Assert.NotNull(start.FindControl<TextBlock>("WhereLine")!.FindAncestorOfType<ScrollViewer>());
        Assert.True(page.Offset.Y > 0, "the form went back to its top");
        window.Close();
    });

    // why: at large text the line is read at the top of the form, before the prompt; at normal text it stays under Start
    [Theory]
    [MemberData(nameof(Ends))]
    public Task The_line_under_Start_goes_above_the_prompt_only_at_large_text(bool open, double text) => OnUi(text, () =>
    {
        var (window, view) = Open("9-start", open);
        var start = view.GetVisualDescendants().OfType<StartView>().Single();
        var line = start.FindControl<TextBlock>("WhereLine")!;
        var box = start.FindControl<TextBox>("PromptBox")!;

        if (text > 1)
        {
            Assert.NotNull(line.FindAncestorOfType<ScrollViewer>());
            Assert.True(line.TranslatePoint(default, window)!.Value.Y < box.TranslatePoint(default, window)!.Value.Y);
        }
        else
        {
            Assert.Null(line.FindAncestorOfType<ScrollViewer>());
        }

        window.Close();
    });
}
