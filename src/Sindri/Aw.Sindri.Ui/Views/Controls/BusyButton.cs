using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Views.Controls;

/// <summary>
/// A button that keeps its words and its width while its work runs (Views/Controls/ButtonStyles.axaml): it shows the spinner
/// and takes no second press. It stays enabled, so the keyboard focus stays on it. It wears the same kinds as a Button (main,
/// plain, icon). The attached <see cref="KeyHintProperty"/> writes the key that does the same inside any button of those kinds.
/// Ported from Clawban, rust/crates/clawban-kit/src/ui/button.rs at aba9edb. See NOTICE.md.
/// </summary>
public sealed class BusyButton : Button
{
    /// <summary>True while the work runs.</summary>
    public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<BusyButton, bool>(nameof(IsBusy));

    /// <summary>The key written after the words, such as "Enter".</summary>
    public static readonly AttachedProperty<string?> KeyHintProperty = AvaloniaProperty.RegisterAttached<BusyButton, Button, string?>("KeyHint");

    static BusyButton()
    {
        _ = IsBusyProperty.Changed.AddClassHandler<BusyButton>((button, _) => button.ShowBusy());
    }

    /// <summary>Gets or sets a value indicating whether the work runs.</summary>
    public bool IsBusy
    {
        get => GetValue(IsBusyProperty);
        set => SetValue(IsBusyProperty, value);
    }

    /// <summary>The kinds' styles select Button, so this one is styled as one.</summary>
    protected override Type StyleKeyOverride => typeof(Button);

    /// <summary>Reads a button's key hint.</summary>
    /// <param name="button">The button.</param>
    /// <returns>The key, or null.</returns>
    public static string? GetKeyHint(Button button) => button.GetValue(KeyHintProperty);

    /// <summary>Sets a button's key hint.</summary>
    /// <param name="button">The button.</param>
    /// <param name="value">The key, or null.</param>
    public static void SetKeyHint(Button button, string? value) => button.SetValue(KeyHintProperty, value);

    /// <inheritdoc />
    protected override void OnClick()
    {
        if (!IsBusy)
        {
            base.OnClick();
        }
    }

    private void ShowBusy()
    {
        PseudoClasses.Set(":busy", IsBusy);
        AutomationProperties.SetItemStatus(this, IsBusy ? "busy" : null);
    }
}
