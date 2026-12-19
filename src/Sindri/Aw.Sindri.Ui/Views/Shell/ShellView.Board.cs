using System.ComponentModel;
using Avalonia.Threading;
using Aw.Sindri.Ui.ViewModels.Board;
using Aw.Sindri.Ui.ViewModels.Shell;

namespace Aw.Sindri.Ui.Views.Shell;

/// <summary>Work's board focus retention (<see cref="ShellWindow"/>, continued): keeps focus in the page region when V flips Board/List or Try again / Connect GitHub hides.</summary>
internal sealed partial class ShellWindow
{
    private void ListenBoard(ShellViewModel shell, bool on)
    {
        if (on)
        {
            shell.Board.PropertyChanged += OnBoardChanged;
        }
        else
        {
            shell.Board.PropertyChanged -= OnBoardChanged;
        }
    }

    private void OnBoardChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(BoardHubViewModel.IsBoard), StringComparison.Ordinal)
            || (string.Equals(e.PropertyName, nameof(BoardHubViewModel.IsFailed), StringComparison.Ordinal) && Shell?.Board.IsFailed == false)
            || (string.Equals(e.PropertyName, nameof(BoardHubViewModel.ShowsConnect), StringComparison.Ordinal) && Shell?.Board.ShowsConnect == false))
        {
            Dispatcher.UIThread.Post(KeepFocus, DispatcherPriority.Loaded);
        }
    }
}
