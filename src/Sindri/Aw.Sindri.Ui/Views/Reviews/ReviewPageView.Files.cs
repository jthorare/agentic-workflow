using Avalonia.Controls;
using Avalonia.Interactivity;
using Aw.Sindri.Ui.ViewModels.Reviews;

namespace Aw.Sindri.Ui.Views.Reviews;

// The Files pane's clicks (#5525 R2): a file card's fold button and a row of the folder tree.
internal sealed partial class ReviewPageView
{
    // A file card's chevron: fold it to its header or open it. The Viewed box is the viewer's own mark and stays as it is.
    private void OnToggleFile(object? sender, RoutedEventArgs e)
    {
        if (sender is Control { DataContext: ReviewDiffFileViewModel file })
        {
            file.IsFolded = !file.IsFolded;
        }
    }

    // A tree row: a folder folds or opens; a file opens in the diff and takes focus.
    private void OnTreeRow(object? sender, RoutedEventArgs e)
    {
        if (sender is not Control { DataContext: ReviewTreeRowViewModel row })
        {
            return;
        }

        if (row.IsFolder)
        {
            row.IsExpanded = !row.IsExpanded;
        }
        else
        {
            Page?.OpenFile(row.Path);
        }
    }
}
