using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Interactivity;
using Avalonia.Media;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>The line under a <see cref="LimitedBox"/> that says that the text was cut. It takes no room without words, and VoiceOver speaks it.</summary>
internal sealed class CutLine : TextBlock
#pragma warning restore MA0182
{
    /// <summary>The line's words have come, so it takes room where it took none.</summary>
    internal static readonly RoutedEvent<RoutedEventArgs> WordsCameEvent =
        RoutedEvent.Register<CutLine, RoutedEventArgs>("WordsCame", RoutingStrategies.Bubble);

    public CutLine()
    {
        // "once": spoken also when the keyboard has it out of sight
        Classes.Add("phone-caption");
        Classes.Add("once");
        TextWrapping = TextWrapping.Wrap;
        IsVisible = false;
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        if (change.Property == TextProperty)
        {
            IsVisible = Text is not null;
            if (IsVisible)
            {
                RaiseEvent(new RoutedEventArgs(WordsCameEvent));
            }
        }
    }
}
