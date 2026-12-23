using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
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
    /// <param name="side">What scrolls the picked item.</param>
    /// <param name="shown">What draws the picked item.</param>
    /// <param name="panes">The tab's list, once the view has its model.</param>
    internal static void Follow(Control view, ScrollViewer side, ItemsControl shown, Func<ListDetail?> panes)
    {
        view.SizeChanged += (_, e) => Fit(view, panes(), e.NewSize.Width);
        view.DataContextChanged += (_, _) => Fit(view, panes(), view.Bounds.Width);
        view.AddHandler(
            GotFocusEvent,
            (_, e) =>
            {
                if (e.Source is StyledElement { DataContext: IListed item })
                {
                    panes()?.Pick(item.Id);
                }
            },
            RoutingStrategies.Bubble);

        // why: another item scrolled down shows its buttons without its title; the same item in new words stays where it was
        string? last = null;
        shown.ContainerPrepared += (_, e) =>
        {
            if (shown.Items[e.Index] is IListed item && !string.Equals(item.Id, last, StringComparison.Ordinal))
            {
                (last, side.Offset) = (item.Id, default);
            }
        };
    }

    private static void Fit(Control view, ListDetail? panes, double width)
    {
        if (panes is null || width <= 0 || panes.IsWide == (width >= Wide))
        {
            return;
        }

        if (!panes.IsWide)
        {
            PickInView(view, panes);
        }

        panes.IsWide = width >= Wide;
        Dispatcher.UIThread.Post(() => Place(view, panes)?.BringIntoView(), DispatcherPriority.Background);
    }

    // Opened: a person who only scrolled goes on with the card they had in front of them.
    private static void PickInView(Control view, ListDetail panes)
    {
        var cards = view.GetVisualDescendants().OfType<ContentPresenter>()
            .SelectMany<ContentPresenter, (IListed Item, double Height)>(c => c.DataContext is IListed item ? [(item, InView(c, view))] : [])
            .Where(static c => c.Height > 0).ToList();
        if (cards.Count > 0 && !cards.Exists(c => ReferenceEquals(c.Item, panes.Picked)))
        {
            panes.Pick(cards.MaxBy(static c => c.Height).Item.Id);
        }
    }

    private static double InView(Control card, Control view)
    {
        var top = card.TranslatePoint(default, view)?.Y ?? view.Bounds.Height;
        return Math.Min(top + card.Bounds.Height, view.Bounds.Height) - Math.Max(top, 0);
    }

    // Where the picked item is: its row beside it, or its card between the others.
    private static Control? Place(Control view, ListDetail panes)
    {
        var drawn = view.GetVisualDescendants().OfType<Control>();
        return panes.IsWide
            ? drawn.FirstOrDefault(static c => c is Button { DataContext: ListRow { IsOn: true } })
            : drawn.FirstOrDefault(c => panes.Picked is { } picked && ReferenceEquals(c.DataContext, picked));
    }
}
