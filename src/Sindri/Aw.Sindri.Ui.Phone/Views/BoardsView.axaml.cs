using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Boards tab.</summary>
internal sealed partial class BoardsView : UserControl
{
    /// <summary>Gets the room around a card: beside the list, the list gives the left side.</summary>
    public static IValueConverter Edges { get; } = new FuncValueConverter<bool, Thickness>(static page => new(page ? 16 : 0, 0, 16, 32));

    /// <summary>Gets how high the pills over both sides, or the lines under the list, may be, from the height around them: what leaves the list its least, and never less than one button.</summary>
    public static IValueConverter PillRoom { get; } = new FuncValueConverter<double, double>(static height => Math.Max(44, height - FirstThenRest.Least));

    /// <summary>Gets how high the board's buttons over both sides may be, from the height of all of it: never more than half.</summary>
    public static IValueConverter SplitRoom { get; } = new FuncValueConverter<double, double>(static height => Math.Max(44, height / 2));

    /// <summary>Gets how wide the board's name may be: the closed phone keeps the rest of the row for the columns.</summary>
    public static IValueConverter NameRoom { get; } = new FuncValueConverter<bool, double>(static wide => wide ? 220 : 132);

    private ModalSheetHost? _over;
    private BoardsViewModel? _boards;
    private BoardSheet? _shown;
    private Control? _pressed;
    private Control? _trigger;

    public BoardsView()
    {
        InitializeComponent();
        // why: the page under a sheet is hidden before the sheet shows, and a hidden button has lost the focus
        AddHandler(Button.ClickEvent, (_, e) => _pressed = e.Source as Control, RoutingStrategies.Tunnel | RoutingStrategies.Bubble, handledEventsToo: true);
        Beside.ItemTemplate = new FuncDataTemplate<PhoneBoardCard>(static (_, _) => new CardView());
        PickList.Follow(this, new PickListParts(Rows.RowList, Rows.RowList, Side, Beside), () => (DataContext as BoardsViewModel)?.Panes);
        DataContextChanged += (_, _) => Watch(DataContext as BoardsViewModel);
        AttachedToVisualTree += (_, _) => ShowSheet();
        SizeChanged += (_, _) => Dispatcher.UIThread.Post(ShowPicked, DispatcherPriority.Loaded);   // the first layout too, and a fold
    }

    private void Watch(BoardsViewModel? boards)
    {
        _boards?.PropertyChanged -= OnBoards;
        _boards = boards;
        boards?.PropertyChanged += OnBoards;
        ShowSheet();
    }

    private void OnBoards(object? sender, PropertyChangedEventArgs e)
    {
        if (string.Equals(e.PropertyName, nameof(BoardsViewModel.HasNoSheet), StringComparison.Ordinal))
        {
            ShowSheet();
        }
        else if (string.Equals(e.PropertyName, nameof(BoardsViewModel.IsSearching), StringComparison.Ordinal) && _boards is { IsSearching: true })
        {
            // why: the box shows only once its binding has run, and a hidden one takes no focus
            Dispatcher.UIThread.Post(() => _ = Find.Focus(), DispatcherPriority.Loaded);
        }
        else if (string.Equals(e.PropertyName, nameof(BoardsViewModel.Pills), StringComparison.Ordinal))
        {
            Dispatcher.UIThread.Post(ShowPicked, DispatcherPriority.Loaded);
        }
    }

    // Rolls a row of pills when its picked one is cut. Not BringIntoView: that would scroll the cards under it too.
    private void ShowPicked()
    {
        foreach (var strip in this.GetVisualDescendants().OfType<ScrollViewer>().Where(static s => s.IsEffectivelyVisible && s.Classes.Contains("strip")))
        {
            if (strip.GetVisualDescendants().OfType<Button>().FirstOrDefault(static b => b.Classes.Contains("on")) is { } pill
                && pill.TranslatePoint(default, strip) is { X: var left })
            {
                // to the start of the row, so that no half word stands before it; the row stops at its own end
                var isWhole = left >= 0 && left + pill.Bounds.Width <= strip.Viewport.Width;
                var end = Math.Max(0, strip.Extent.Width - strip.Viewport.Width);
                strip.Offset = isWhole ? strip.Offset : strip.Offset.WithX(Math.Clamp(strip.Offset.X + left, 0, end));
            }
        }
    }

    private void ShowSheet()
    {
        if (_boards?.Sheet is not { } sheet)
        {
            if (_shown is not null)
            {
                _shown = null;
                _over?.Dismiss();
            }

            return;
        }

        if (ReferenceEquals(_shown, sheet) || TopLevel.GetTopLevel(this) is null)
        {
            return;
        }

        // why: a sheet that opens another one gives the focus back to what opened the first
        _trigger = _shown is null ? _pressed ?? this : _trigger;
        _shown = sheet;
        _over ??= Host();
        _over.Present(
            _trigger ?? this, sheet.Title, new BoardSheetView { DataContext = sheet }, MayClose,
            () => this.GetVisualDescendants().OfType<Button>()
            .FirstOrDefault(static b => b.IsEffectivelyVisible));
    }

    // The home page's own, which covers the tab bar too. A board that stands alone brings one.
    private ModalSheetHost Host()
    {
        if (this.FindAncestorOfType<HomeView>() is { } home)
        {
            return home.Sheets;
        }

        var own = new ModalSheetHost();
        All.Children.Add(own);
        return own;
    }

    // The host asks before it goes. Once the board has let the sheet go, there is nothing to ask.
    private bool MayClose()
    {
        if (_boards?.Sheet is not { } sheet)
        {
            return true;
        }

        if (!sheet.MayClose())
        {
            return false;
        }

        _boards.CloseSheet();
        return true;
    }
}
