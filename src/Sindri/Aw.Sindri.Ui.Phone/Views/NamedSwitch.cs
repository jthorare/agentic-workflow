using Avalonia;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: the screens' axaml places it, which the analyzer cannot see
/// <summary>A switch whose spoken name tells its state.</summary>
internal sealed class NamedSwitch : ToggleSwitch
#pragma warning restore MA0182
{
    /// <summary>What the switch is for: the spoken name is these words and its state.</summary>
    public static readonly StyledProperty<string?> SaysProperty = AvaloniaProperty.Register<NamedSwitch, string?>(nameof(Says));

    public string? Says
    {
        get => GetValue(SaysProperty);
        set => SetValue(SaysProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(ToggleSwitch);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        SpokenState.Follow(this, change, SaysProperty);
    }
}
