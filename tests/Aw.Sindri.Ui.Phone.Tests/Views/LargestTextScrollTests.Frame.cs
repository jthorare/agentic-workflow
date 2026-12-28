using Avalonia.Controls;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>The first frame with the keyboard (issue 6651).</summary>
public sealed partial class LargestTextScrollTests
{
    // What the next frame draws: the layout has run and nothing that was posted for later.
    [Theory]
    [InlineData(271)]
    [InlineData(SeenKeyboard)]
    public Task The_answer_box_is_in_the_first_frame_with_the_keyboard(double keyboard) => OnUi(33d / 17, () =>
    {
        var (window, view) = Open("7d-needs-you-refused", open: false);
        var box = view.GetVisualDescendants().OfType<TextBox>().First(static b => b.IsEffectivelyVisible);
        box.BringIntoView();
        Settle();
        Assert.True(box.Focus(), "the box did not take the focus");
        Dispatcher.UIThread.RunJobs();

        view.Fit(default, keyboard);
        window.UpdateLayout();

        AssertAbove(box, window, keyboard);
        window.Close();
    });
}
