using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;

namespace Aw.Sindri.Ui.Views.Projects;

#pragma warning disable MA0182 // why: ProjectsPage.axaml places it in a data template, which the analyzer cannot see
/// <summary>One project's row on the Projects page: a click on it is passed up to the page as a routed event, which opens its sheet. Enter and the arrow keys are the page's.</summary>
internal sealed partial class ProjectRow : UserControl
{
    /// <summary>A click: open the project's sheet.</summary>
    public static readonly RoutedEvent<RoutedEventArgs> OpenEvent = RoutedEvent.Register<ProjectRow, RoutedEventArgs>(nameof(OpenEvent), RoutingStrategies.Bubble);

    // Under about 80 px the reason would show a few letters and an ellipsis: it goes whole (still laid out, so it comes back when the cell grows) and the health dot says the level.
    private const double MinReasonWidth = 80;

    public ProjectRow()
    {
        InitializeComponent();
        AddHandler(PointerReleasedEvent, OnPointerReleased);
        ProjectRowReason.SizeChanged += OnReasonSized;
    }

    private void OnReasonSized(object? sender, SizeChangedEventArgs e) => ProjectRowReason.Opacity = e.NewSize.Width < MinReasonWidth ? 0 : 1;

    private void OnPointerReleased(object? sender, PointerReleasedEventArgs e)
    {
        // A release on the breakdown belongs to its button, even if it bubbles after the flyout opens.
        if (ProjectRowDetails.IsEffectivelyVisible && new Avalonia.Rect(ProjectRowDetails.Bounds.Size).Contains(e.GetPosition(ProjectRowDetails)))
        {
            return;
        }

        if (e.InitialPressMouseButton == MouseButton.Left && new Avalonia.Rect(Bounds.Size).Contains(e.GetPosition(this)))
        {
            RaiseEvent(new RoutedEventArgs(OpenEvent, this));
        }
    }
}
#pragma warning restore MA0182
