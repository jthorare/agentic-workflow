using Avalonia;
using Avalonia.Controls.Primitives;

namespace Aw.Sindri.Ui.Phone.Views;

/// <summary>A button that stays on, whose spoken name tells its state, as <see cref="NamedSwitch"/> does.</summary>
internal sealed class NamedToggle : ToggleButton
{
    /// <summary>What the button is for: the spoken name is these words and its state.</summary>
    public static readonly StyledProperty<string?> SaysProperty = AvaloniaProperty.Register<NamedToggle, string?>(nameof(Says));

    public string? Says
    {
        get => GetValue(SaysProperty);
        set => SetValue(SaysProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(ToggleButton);

    protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
    {
        base.OnPropertyChanged(change);
        SpokenState.Follow(this, change, SaysProperty);
    }
}
