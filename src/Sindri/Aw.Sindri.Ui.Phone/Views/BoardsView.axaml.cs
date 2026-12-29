using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Templates;
using Avalonia.Data.Converters;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Aw.Sindri.Ui.Phone.Layout;
using Aw.Sindri.Ui.Phone.ViewModels;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>The Boards tab.</summary>
internal sealed partial class BoardsView : UserControl
{
    /// <summary>Gets the room around a card: beside the list, the list gives the left side.</summary>
    public static IValueConverter Edges { get; } = new FuncValueConverter<bool, Thickness>(static page => new(page ? 16 : 0, 0, 16, 16));

    /// <summary>Gets how high the pills over both sides, or the lines under the list, may be, from the height around them: what leaves the list its least, and never less than one button.</summary>
    public static IValueConverter PillRoom { get; } = new FuncValueConverter<double, double>(static height => Math.Max(44, height - FirstThenRest.Least));

    public BoardsView()
    {
        InitializeComponent();
        Beside.ItemTemplate = new FuncDataTemplate<PhoneBoardCard>(static (_, _) => new CardView());
        PickList.Follow(this, Rows.RowList, Side, Beside, () => (DataContext as BoardsViewModel)?.Panes);
        PillScroll.ScrollChanged += (_, e) =>
        {
            // why: only when the room or the pills change size, so a reload does not take the pills from a finger
            if (e.ExtentDelta != default || e.ViewportDelta != default)
            {
                Dispatcher.UIThread.Post(() => ShowPicked(PillScroll), DispatcherPriority.Background);
            }
        };
    }

    // The picked board, then the picked column, which wins when both do not fit. The offset alone moves: BringIntoView would scroll the page too.
    private static void ShowPicked(ScrollViewer pills)
    {
        if (pills.Content is not Control content)
        {
            return;
        }

        var top = pills.Offset.Y;
        foreach (var pill in content.GetVisualDescendants().OfType<Button>().Where(static b => b.IsEffectivelyVisible && b.Classes.Contains("on")))
        {
            if (pill.TranslatePoint(default, content) is { } at)
            {
                top = Math.Min(at.Y, Math.Max(top, at.Y + pill.Bounds.Height - pills.Viewport.Height));
            }
        }

        pills.Offset = new Vector(0, top);
    }
}
