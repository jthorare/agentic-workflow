using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.ViewModels.Context;
using Aw.Sindri.Ui.Views.Controls;

namespace Aw.Sindri.Ui.Views.Context;

#pragma warning disable MA0182 // why: ShellWindow.axaml places it in a Deferred template, which the analyzer cannot see
/// <summary>The Context page (U9a owns this class): the head, the control row and the stage.</summary>
internal sealed partial class ContextPage : UserControl
{
    private const double StageMinimum = 420;
    private const double PageEdge = 24;   // the room the page keeps under the stage
    private ContextPageViewModel? _page;
    private ScrollViewer? _scroller;
    private Control? _opener;   // the button that opened the page sheet, for the focus to return to

    public ContextPage()
    {
        InitializeComponent();
        ContextStack.Canvas.EmptyClicked += (_, _) => _page?.CloseInspector();   // a click on the empty canvas closes the inspector
        AddHandler(Whole.PagesSectionView.AddSeveralRequestedEvent, (_, e) => _page?.OpenAddSeveralPages(noConcept: ReferenceEquals(e.Source, NoConceptPages)));
        NoConceptPages.RetryRequested += (_, _) => _ = _page?.OpenNoConcept();
        NoConceptPages.CloseRequested += (_, _) =>
        {
            _ = _page?.CloseNoConcept();
            _ = ContextNoConceptLink.Focus(NavigationMethod.Tab);
        };
    }

    /// <inheritdoc/>
    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        _page?.PropertyChanged -= OnPageChanged;
        _page = DataContext as ContextPageViewModel;
        if (_page is not null)
        {
            _page.PropertyChanged += OnPageChanged;
            Sync(_page);
        }
    }

    /// <inheritdoc/>
    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _scroller = this.FindAncestorOfType<ScrollViewer>();
        _scroller?.PropertyChanged += OnScrollerChanged;
        LayoutUpdated += OnLayoutUpdated;   // a banner that shows above the stage moves it: the height follows
        ContextStack.DataContext = _page?.Map;
        FitStage();
    }

    /// <inheritdoc/>
    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _scroller?.PropertyChanged -= OnScrollerChanged;
        _scroller = null;
        LayoutUpdated -= OnLayoutUpdated;

        base.OnDetachedFromVisualTree(e);
    }

    /// <inheritdoc/>
    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (!e.Handled && e.Source is not TextBox)
        {
            e.Handled = HandleKey(e);
        }
    }

    private bool HandleKey(KeyEventArgs e)
    {
        if (e.Key == Key.Oem2 && e.KeyModifiers == KeyModifiers.None)
        {
            return AnchorBox.Focus(NavigationMethod.Tab);   // / goes to the question box from anywhere on the page
        }

        if (_page is not { } page)
        {
            return false;
        }

        return e.KeyModifiers == KeyModifiers.None ? Handle(page, e.Key) : e.KeyModifiers == KeyModifiers.Alt && e.Key == Key.Left && page.Up();   // Alt+Left goes up a layer, as Backspace does
    }

    // Esc closes the inspector; J and K walk the nodes; F and M choose the view (F3 spec 1 §5).
    private bool Handle(ContextPageViewModel page, Key key)
    {
        if (key == Key.Escape)
        {
            return page.Back();   // the inspector closes first, then the camera goes back to the whole map
        }

        if (key == Key.Back)
        {
            return page.Up();   // one layer up: the node, the query, the feature, the concept
        }

        if (key is Key.F or Key.M)
        {
            page.ChooseView(files: key == Key.F);
            return true;
        }

        if (key is Key.J or Key.K && page.MapVisible)
        {
            _ = RevealAfter(key == Key.J ? page.SelectNext() : page.SelectPrevious());
            return true;
        }

        return false;
    }

    // The canvas pans the chosen node out from under the inspector (480 px over the right edge).
    private async Task RevealAfter(Task choose)
    {
        await choose.ConfigureAwait(true);
        if (_page?.Map is { SelectedKey: { } key } map && map.Node(key) is { } node)
        {
            ContextStack.Canvas.Reveal(new Rect(node.X, node.Y, node.Width, node.Height), rightInset: 480);
        }
    }

    // Enter in the anchor box reads the lenses for what is typed.
    private void OnAnchorKey(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Enter && DataContext is ContextPageViewModel page)
        {
            e.Handled = true;
            _ = page.Submit();
        }
        else if (e.Key == Key.Escape && DataContext is ContextPageViewModel back && back.Back())
        {
            e.Handled = true;   // the page's own handler skips keys typed in a text box, which is where focus sits after a query
        }
    }

    // The clear button goes when the box is empty; a person who pressed it keeps focus, in the box they cleared.
    private void ShowClear(bool shown)
    {
        if (!shown)
        {
            FocusHandOff.Before(AnchorClear, AnchorBox);
        }

        AnchorClear.IsVisible = shown;
    }

    // The clear button: the box empties and the map is whole again.
    private void OnClearSearch(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ContextPageViewModel page)
        {
            page.ClearSearch();
        }
    }

    // The head's "Pages in no concept (N)": the panel opens and reads them; focus goes to its head.
    private void OnNoConcept(object? sender, RoutedEventArgs e)
    {
        _ = _page?.OpenNoConcept();
        NoConceptPages.FocusHead();
    }

    // The back button on the failure row of a concept's map: up to the concepts.
    private void OnUp(object? sender, RoutedEventArgs e) => _page?.Up();

    // Retry on the failure row: the whole map is read again.
    private void OnRetryWhole(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ContextPageViewModel page)
        {
            _ = page.ReadMapTop(CancellationToken.None);
        }
    }

    // Retry on the item note: See its context is made again.
    private void OnRetryItem(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ContextPageViewModel page)
        {
            _ = page.RetryItem(CancellationToken.None);
        }
    }

    // View build job on the Building overlay: the Jobs page opens on that job.
    private void OnViewBuildJob(object? sender, RoutedEventArgs e)
    {
        if (DataContext is ContextPageViewModel page)
        {
            page.RequestBuildJob();
        }
    }

    private void OnShowDecision(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { DataContext: AnswerDecision decision } && DataContext is ContextPageViewModel page)
        {
            page.ShowQuote(decision);
        }
    }

    private void OnPick(object? sender, RoutedEventArgs e)
    {
        if (sender is Button { Tag: string anchor } button && DataContext is ContextPageViewModel page)
        {
            _ = page.Pick(anchor, (button.DataContext as ContextChoice)?.Title);
        }
    }

    private void OnPageChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (_page is not null && string.Equals(e.PropertyName, nameof(ContextPageViewModel.Map), StringComparison.Ordinal))
        {
            Sync(_page);
        }
        else if (_page is not null && IsSheetProperty(e.PropertyName))
        {
            SheetFocus(_page.ShowPageSheet || _page.ShowAddSeveralPages);
        }
        else if (_page is not null && string.Equals(e.PropertyName, nameof(ContextPageViewModel.AnchorText), StringComparison.Ordinal))
        {
            ShowClear(_page.AnchorText.Length > 0);   // the clear button shows while the box holds something
        }
    }

    // Closing the page sheet puts focus back on the button that opened it; that button was drawn again when the section read its pages, so the section's head takes it then.
    private void ReturnFocus()
    {
        var opener = _opener;
        _opener = null;
        Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (opener is { IsEffectivelyVisible: true } && TopLevel.GetTopLevel(opener) is not null)
            {
                _ = opener.Focus(NavigationMethod.Tab);
            }
            else if (NoConceptPages.IsEffectivelyVisible)
            {
                NoConceptPages.FocusHead();
            }
            else
            {
                WholeMap.FindControl<Whole.PagesSectionView>("WholePages")?.FocusHead();
            }
        }, Avalonia.Threading.DispatcherPriority.Loaded);
    }

    // The parts of the control row the view model does not bind.
    private void Sync(ContextPageViewModel page)
    {
        ContextStack.DataContext = page.Map;
        ShowClear(page.AnchorText.Length > 0);
        Dispatch(FitStage);
    }

    private static void Dispatch(Action action) => Avalonia.Threading.Dispatcher.UIThread.Post(action);

    private void OnLayoutUpdated(object? sender, EventArgs e) => FitStage();

    private void OnScrollerChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property == ScrollViewer.ViewportProperty)
        {
            FitStage();
        }
    }

    // Everything the page holds under the stage (the hint row, the row gaps, any bottom margin), read from the content's wanted height so none of it has to be modelled: left unsubtracted, it is scrolled out of the window.
    // The wanted height, not the extent: the extent grows to fill the viewport, so a short page would read as having room under the stage.
    private static double UnderStage(ScrollViewer scroller, double stageBottom) => scroller.Content is Avalonia.Layout.Layoutable content ? Math.Max(0, content.DesiredSize.Height - stageBottom) : 0;

    // The page scrolls, so the stage cannot fill what is left; it is given the viewport's height under its own top.
    private void FitStage()
    {
        if (_scroller is not { } scroller || scroller.Viewport.Height <= 0)
        {
            return;
        }

        // The stage fills what the window leaves: the viewport less where the page starts in it, where the stage starts in the page, and the edge. It starts at the top of its row, so a row taller than it never centres it.
        var top = ContextStageHost.TranslatePoint(default, this)?.Y ?? 0;
        var start = scroller.Content is Visual content ? this.TranslatePoint(default, content)?.Y ?? 0 : 0;
        var under = UnderStage(scroller, start + top + ContextStageHost.Bounds.Height);
        var height = Math.Max(StageMinimum, scroller.Viewport.Height - start - top - PageEdge - under);
        if (Math.Abs(ContextStageHost.Height - height) > 0.5 || double.IsNaN(ContextStageHost.Height))
        {
            ContextStageHost.Height = height;
        }
    }
}
#pragma warning restore MA0182
