using Avalonia;
using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Reviews;
using Aw.Sindri.Ui.Phone.ViewModels;
using Aw.Sindri.Ui.Views;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A pull request's page: the guide, the panels or the diff, each with the whole page to itself.</summary>
internal sealed partial class ReviewDetailView : UserControl
{
    /// <summary>Gets the third of the page that a note may take, and never less than a button.</summary>
    public static FuncValueConverter<double, double> Third { get; } = new(static height => Math.Max(44, height / 3));

    private readonly AvaloniaLauncher _browser;
    private ListDetail? _panes;

    public ReviewDetailView()
    {
        InitializeComponent();
        _browser = new AvaloniaLauncher(() => TopLevel.GetTopLevel(this));
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        _panes = (this.FindAncestorOfType<ReviewsView>()?.DataContext as ReviewsViewModel)?.Panes;
        _panes?.PropertyChanged += OnPanes;
        ShowBack();
    }

    protected override void OnDetachedFromVisualTree(VisualTreeAttachmentEventArgs e)
    {
        _panes?.PropertyChanged -= OnPanes;
        base.OnDetachedFromVisualTree(e);
    }

    private void OnPanes(object? sender, System.ComponentModel.PropertyChangedEventArgs e) => ShowBack();

    // Beside the list there is nothing to go back to, and the page says which pull request it is.
    private void ShowBack() => (BackButton.IsVisible, Ref.IsVisible) = (_panes?.IsPage == true, _panes?.IsPage != true);

    private void OnBack(object? sender, RoutedEventArgs e) => _panes?.Back.Execute(parameter: null);

    private void OnGitHub(object? sender, RoutedEventArgs e) => Browse((DataContext as PhoneReviewDetailViewModel)?.Address);

    private void OnLine(object? sender, RoutedEventArgs e) => Browse(((sender as Control)?.DataContext as PhoneReviewLine)?.Address);

    private void Browse(Uri? address)
    {
        if (address is not null && DataContext is PhoneReviewDetailViewModel pull)
        {
            _ = pull.Link.Open(address, _browser.OpenUri);
        }
    }
}
