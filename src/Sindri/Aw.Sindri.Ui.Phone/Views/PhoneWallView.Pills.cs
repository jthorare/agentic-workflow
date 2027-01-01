using Avalonia.Controls;
using Avalonia.Data.Converters;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

// The row of sessions. The closed phone shows one or two pills of it, and the lit one is the only name its pane has there.
internal sealed partial class PhoneWallView
{
    // the row's inset on the left, and the widest a pill gets where there is room
    private const double Inset = 16;
    private const double WidestPill = 204;

    private int _revealed = -1;

    /// <summary>Gets how wide a pill may be in a row of a width. A longer name ends in dots, instead of under the buttons beside the row.</summary>
    public static IValueConverter PillRoom { get; } = new FuncValueConverter<double, double>(static row => Math.Clamp(row - Inset, 44, WidestPill));

    // why: only when another one is lit, or the row would go back each time a session's state changes
    private void Reveal()
    {
        var pills = _heard?.Pills ?? [];
        var lit = Enumerable.Range(0, pills.Count).FirstOrDefault(i => pills[i].IsSelected, -1);
        if (lit == _revealed)
        {
            return;
        }

        _revealed = lit;
        Dispatcher.UIThread.Post(() => WallPills.ContainerFromIndex(lit)?.BringIntoView(), DispatcherPriority.Background);   // after its layout
    }
}
