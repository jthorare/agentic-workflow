using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Templates;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Reviews;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Reviews tab: the list, the picked pull request beside it or over it, and the form that lies over both.</summary>
internal sealed partial class ReviewsView : UserControl
{
    private ReviewsViewModel? _tab;
    private bool _wasPage;
    private string? _opened;

    public ReviewsView()
    {
        InitializeComponent();
        Beside.ItemTemplate = new FuncDataTemplate<PhoneReviewDetailViewModel>(static (_, _) => new ReviewDetailView());
        // why: each part of a pull request scrolls by itself and each has a view of its own, so there is no scroller to take back to the top
        PickList.Follow(this, new PickListParts(Rows, Rows, new ScrollViewer(), Beside), () => (DataContext as ReviewsViewModel)?.Panes);
        DataContextChanged += (_, _) => Follow(DataContext as ReviewsViewModel);
    }

    private void Follow(ReviewsViewModel? tab)
    {
        if (_tab is { } old)
        {
            old.PropertyChanged -= OnTab;
            old.Panes.PropertyChanged -= OnPanes;
        }

        _tab = tab;
        if (tab is not null)
        {
            tab.PropertyChanged += OnTab;
            tab.Panes.PropertyChanged += OnPanes;
            // why: a page that was open before this view was made is no page that opens now, and must not take the focus
            _wasPage = tab.Panes.IsPage;
            ShowSheet();
        }
    }

    private void OnTab(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(ReviewsViewModel.Sheet), StringComparison.Ordinal))
        {
            ShowSheet();
        }
    }

    private void ShowSheet()
    {
        if (_tab is not { } tab)
        {
            return;
        }

        Control? content = tab.Sheet switch
        {
            ReviewSubmitSheetViewModel => new ReviewSubmitSheet(),
            ReviewFixSheetViewModel => new ReviewFixSheet(),
            ReviewMergeSheetViewModel => new ReviewMergeSheet(),
            _ => null,
        };
        if (content is not null && tab.Sheet is { } sheet)
        {
            content.DataContext = sheet;
            // why: a line of the diff can't take the focus back, and the page is hidden until the sheet is gone. So no opener is named, and the page's
            // Review button gets the focus once it shows again.
            SheetHost.Present(SheetHost, sheet.Title, content, tab.CloseSheet, () => Detail?.ReviewButton);
        }
        else if (SheetHost.IsVisible)
        {
            SheetHost.Dismiss();
        }
    }

    private ReviewDetailView? Detail => Beside.GetVisualDescendants().OfType<ReviewDetailView>().FirstOrDefault();

    // why: a page that opens over the rows takes the focus along, and "Back" gives it to the row it came from, so that VoiceOver and a keyboard stay in place
    private void OnPanes(object? sender, PropertyChangedEventArgs e)
    {
        if (_tab?.Panes is not { } panes || panes.IsPage == _wasPage)
        {
            return;
        }

        _wasPage = panes.IsPage;
        if (!panes.IsWide)
        {
            _opened = _wasPage ? panes.Picked?.Id : _opened;
            Dispatcher.UIThread.Post(MoveFocus, DispatcherPriority.Background);
        }
    }

    private void MoveFocus()
    {
        // why: a box that is being typed in keeps its keyboard
        if (_tab?.Panes is { IsWide: false } panes && TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox)
        {
            _ = (panes.IsPage ? Detail?.BackButton : RowOf(_opened))?.Focus();
        }
    }

    private Button? RowOf(string? id)
    {
        var at = _tab?.Lines.ToList().FindIndex(l => l is PhoneReviewRow row && string.Equals(row.Id, id, StringComparison.Ordinal)) ?? -1;
        return at < 0 ? null : (Rows.ContainerFromIndex(at) as ContentPresenter)?.Child as Button;
    }
}
