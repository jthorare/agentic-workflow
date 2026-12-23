using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The list beside the picked item.</summary>
internal sealed partial class PickList : UserControl
{
    // The width from which a list and the picked item sit side by side (.agents/rules/iphone-duo.md).
    private const double Wide = 700;

    public PickList()
    {
        InitializeComponent();
    }

    /// <summary>Tells a tab's list how wide its view is, and picks the item a person works in, so that opening the phone shows that one.</summary>
    /// <param name="view">The tab's view.</param>
    /// <param name="panes">The tab's list, once the view has its model.</param>
    internal static void Follow(Control view, Func<ListDetail?> panes)
    {
        view.SizeChanged += (_, e) => Fit(view, panes(), e.NewSize.Width);
        view.DataContextChanged += (_, _) => Fit(view, panes(), view.Bounds.Width);
        view.AddHandler(
            GotFocusEvent,
            (_, e) =>
            {
                if (e.Source is StyledElement { DataContext: IListed item })
                {
                    panes()?.Pick(item);
                }
            },
            RoutingStrategies.Bubble);
    }

    private static void Fit(Control view, ListDetail? panes, double width)
    {
        if (panes is null || width <= 0 || panes.IsWide == (width >= Wide))
        {
            return;
        }

        panes.IsWide = width >= Wide;

        // Folded: every item shows again, and the picked one is brought into view once they are laid out.
        if (!panes.IsWide && panes.Picked is { } picked)
        {
            Dispatcher.UIThread.Post(
                () => view.GetVisualDescendants().OfType<Control>().FirstOrDefault(c => ReferenceEquals(c.DataContext, picked))?.BringIntoView(),
                DispatcherPriority.Background);
        }
    }
}
