using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Tests.Views;

/// <summary>A short list, with every row built.</summary>
public sealed partial class PickListNearTests
{
    // why: here a row more or less changes the list's height, so the read's own layout keeps the place too, and it must be kept only once
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task A_read_that_changes_the_height_above_keeps_the_top_row(bool adds) => OnUi(() =>
    {
        var (window, items, panes) = Show(count: 16);
        ScrollTo(window, 200);
        var (row, share) = Top(window);

        if (adds)
        {
            items.Insert(0, new Card("new"));
        }
        else
        {
            items.RemoveAt(0);
        }

        panes.Update();
        Dispatcher.UIThread.RunJobs();

        AssertTop(window, row, share);
        window.Close();
    });
}
