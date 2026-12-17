using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace Aw.Sindri.Ui.Views.Linear;

/// <summary>
/// The since-you-looked groups under the page's scroll (<see cref="LinearWorkView"/>, continued; #5228). While a group's rows run past the top of the page's
/// viewport, the group's own header stays at that top: it says which group the rows are in, how many issues the card holds and what Mark all seen covers, and
/// keeps Show fewer in reach. The header is the real one, moved by a render transform, so nothing is laid out again: a scroll costs one pass over the groups
/// (three at most), never over the rows. A row that takes keyboard focus under the header is scrolled out from under it, so its focus ring shows.
/// </summary>
internal sealed partial class LinearWorkView
{
    private ScrollViewer? _scroll;
    private ScrollContentPresenter? _presenter;
    private bool _stripFocusHooked;

    /// <summary>The top of the pinned headers in the viewport: 0, or the height of what the page itself keeps at the viewport's top (a pinned filter bar).</summary>
    internal double PinTop { get; set; }

    /// <inheritdoc />
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroll = this.FindAncestorOfType<ScrollViewer>();
        _presenter = null;
        _scroll?.ScrollChanged += OnPageScrolled;
        if (!_stripFocusHooked)
        {
            _stripFocusHooked = true;
            LinearStripGroups.AddHandler(GotFocusEvent, (_, focus) => OnStripFocus(focus.Source), RoutingStrategies.Bubble);
        }
    }

    /// <inheritdoc />
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _scroll?.ScrollChanged -= OnPageScrolled;
        (_scroll, _presenter) = (null, null);
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPageScrolled(object? sender, ScrollChangedEventArgs e) => PinGroupHeaders();

    /// <summary>Moves each group's header to where the scroll puts it: at rest above its rows, or at the viewport's top while its rows run past it, never below its last row.</summary>
    internal void PinGroupHeaders()
    {
        foreach (var (group, header) in StripGroupParts())
        {
            var shift = group.IsEffectivelyVisible && TopInViewport(group) is { } top
                ? Math.Round(Math.Clamp(PinTop - top, 0, Math.Max(0, group.Bounds.Height - header.Bounds.Height)), MidpointRounding.AwayFromZero)
                : 0;
            if (header.RenderTransform is not TranslateTransform move)
            {
                header.RenderTransform = move = new TranslateTransform();
            }

            if (Math.Abs(move.Y - shift) > 0.01)
            {
                move.Y = shift;
            }

            header.Classes.Set("pinned", shift > 0);
        }
    }

    // A row that took focus (Tab, an arrow) under its group's pinned header: the page scrolls back by what the header covers.
    private void OnStripFocus(object? source)
    {
        if (source is Control row && string.Equals(row.Name, "LinearSinceRowOpen", StringComparison.Ordinal))
        {
            Dispatcher.UIThread.Post(() => RevealUnderHeader(row), DispatcherPriority.Loaded);   // after the focus's own bring-into-view
        }
    }

    /// <summary>Scrolls a row of a group out from under the group's pinned header; a row the header doesn't cover stays where it is.</summary>
    /// <param name="row">A control of a since-you-looked row.</param>
    internal void RevealUnderHeader(Control row)
    {
        if (_scroll is not { } scroll || row.FindAncestorOfType<ItemsControl>()?.Parent is not StackPanel { Children: [Border header, ..] } group)
        {
            return;
        }

        if (TopInViewport(group) is not { } groupTop || TopInViewport(row) is not { } rowTop)
        {
            return;
        }

        var covered = PinTop + header.Bounds.Height - rowTop;
        if (groupTop < PinTop && covered > 0)
        {
            scroll.Offset = new Vector(scroll.Offset.X, Math.Max(0, scroll.Offset.Y - covered));
        }
    }

    // Show fewer on a pinned header folds the group above the viewport: the page goes back to the group's top first, so the header and its first rows stay in view.
    private void RevealGroupTop(Control inHeader)
    {
        if (_scroll is not { } scroll)
        {
            return;
        }

        foreach (var (group, header) in StripGroupParts())
        {
            if (header.IsVisualAncestorOf(inHeader) && TopInViewport(group) is { } top && top < PinTop)
            {
                scroll.Offset = new Vector(scroll.Offset.X, Math.Max(0, scroll.Offset.Y + top - PinTop));
                return;
            }
        }
    }

    // Where a visual's top is in the viewport: its place in the scrolled content less the scroll's offset. The offset is the scroll's own value, so the answer is
    // right inside a scroll event too, before the layout pass that moves the content.
    private double? TopInViewport(Visual visual)
    {
        _presenter ??= _scroll?.FindDescendantOfType<ScrollContentPresenter>();
        return _scroll is { } scroll && _presenter?.Child is { } content && visual.TranslatePoint(default, content) is { } at ? at.Y - scroll.Offset.Y : null;
    }

    // Each realized group's panel and its header (the panel's first child), from the groups' containers: no walk over the rows.
    private IEnumerable<(StackPanel Group, Border Header)> StripGroupParts()
    {
        foreach (var container in LinearStripGroups.GetRealizedContainers())
        {
            if (container is ContentPresenter { Child: StackPanel { Children: [Border header, ..] } group })
            {
                yield return (group, header);
            }
        }
    }
}
