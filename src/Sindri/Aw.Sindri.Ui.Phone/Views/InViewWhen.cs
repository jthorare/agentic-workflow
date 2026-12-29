using Avalonia;
using Avalonia.Controls;
using Avalonia.Threading;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>Brings a line into view when its number changes. A line that is only being made moves nothing.</summary>
internal static class InViewWhen
{
    /// <summary>The number that the line's page binds.</summary>
    public static readonly AttachedProperty<int> StampProperty = AvaloniaProperty.RegisterAttached<TextBlock, int>("Stamp", typeof(InViewWhen));

    static InViewWhen() => _ = StampProperty.Changed.AddClassHandler<TextBlock>(static (line, _) =>
    {
        if (line.IsLoaded)
        {
            // why: the line has its place only after the next layout. One that is in view already moves nothing.
            Dispatcher.UIThread.Post(
                () =>
                {
                    if (line.IsEffectivelyVisible)
                    {
                        line.BringIntoView();
                    }
                },
                DispatcherPriority.Background);
        }
    });

    /// <summary>Gets the line's number.</summary>
    /// <param name="line">The line.</param>
    /// <returns>The number.</returns>
    public static int GetStamp(TextBlock line) => line.GetValue(StampProperty);

    /// <summary>Sets the line's number.</summary>
    /// <param name="line">The line.</param>
    /// <param name="stamp">The number.</param>
    public static void SetStamp(TextBlock line, int stamp) => line.SetValue(StampProperty, stamp);
}
