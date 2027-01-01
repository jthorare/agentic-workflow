using Avalonia.Controls;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The form that adds a project, inside the tab's <see cref="ModalSheetHost"/>.</summary>
internal sealed partial class ProjectAddSheet : UserControl
{
    public ProjectAddSheet()
    {
        InitializeComponent();
    }

    /// <summary>The person lets go what they typed.</summary>
    internal event EventHandler? Discarded;

    private void OnDiscard(object? sender, RoutedEventArgs e) => Discarded?.Invoke(this, EventArgs.Empty);
}
