using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Input;

namespace Aw.Sindri.Ui.Views.Controls;

/// <summary>
/// A button that keeps its words and its width while its work runs (Views/Controls/ButtonStyles.axaml): it shows the spinner
/// and takes no second press. It stays enabled, so the keyboard focus stays on it. A screen reader hears "busy" after its name. It wears the same kinds as a Button (main,
/// plain, icon). The attached <see cref="KeyHintProperty"/> writes the key that does the same inside any button of those kinds.
/// Ported from Clawban, rust/crates/clawban-kit/src/ui/button.rs at aba9edb. See NOTICE.md.
/// </summary>
public sealed class BusyButton : Button
{
    /// <summary>True while the work runs.</summary>
    public static readonly StyledProperty<bool> IsBusyProperty = AvaloniaProperty.Register<BusyButton, bool>(nameof(IsBusy));

    /// <summary>The key written after the words, such as "Enter".</summary>
    public static readonly AttachedProperty<string?> KeyHintProperty = AvaloniaProperty.RegisterAttached<BusyButton, Button, string?>("KeyHint");

    // The accelerator key the key hint wrote, so that a caller's own is left alone.
    private static readonly AttachedProperty<string?> _hintKeyProperty = AvaloniaProperty.RegisterAttached<BusyButton, Button, string?>("HintKey");

    // The help text the key hint wrote, so that a caller's own help text is left alone.
    private static readonly AttachedProperty<string?> _hintHelpProperty = AvaloniaProperty.RegisterAttached<BusyButton, Button, string?>("HintHelp");


    static BusyButton()
    {
        _ = IsBusyProperty.Changed.AddClassHandler<BusyButton>((button, _) => button.ShowBusy());

        // A hot key with a Command runs it without a press (Avalonia's HotKeyManager), so OnClick can't stop it: a busy
        // button has no hot key. What the caller sets meanwhile, null too, is what comes back.
        HotKeyProperty.OverrideMetadata<BusyButton>(new StyledPropertyMetadata<KeyGesture?>(coerce: (o, gesture) => ((BusyButton)o).IsBusy ? null : gesture));
        _ = KeyHintProperty.Changed.AddClassHandler<Button>((button, _) => Describe(button));
        _ = ToolTip.TipProperty.Changed.AddClassHandler<Button>((button, _) => Describe(button));
    }

    /// <summary>Initializes a new instance of the <see cref="BusyButton"/> class.</summary>
    public BusyButton()
    {
        // macOS says a changed name only for a live element.
        AutomationProperties.SetLiveSetting(this, AutomationLiveSetting.Polite);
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

    /// <inheritdoc />
    protected override AutomationPeer OnCreateAutomationPeer() => new BusyButtonAutomationPeer(this);

    // Help text is what macOS and Linux readers both get; the accelerator key reaches Linux and Windows.
    private static void Describe(Button button)
    {
        var key = GetKeyHint(button);
        if (string.IsNullOrEmpty(key) && button.GetValue(_hintKeyProperty) is null && button.GetValue(_hintHelpProperty) is null)
        {
            return;
        }

        DescribeKey(button, key);
        DescribeHelp(button, key);
    }

    private static void DescribeKey(Button button, string? key) =>
        Write(button, _hintKeyProperty, AutomationProperties.GetAcceleratorKey(button), string.IsNullOrEmpty(key) ? null : key, static (b, text) => AutomationProperties.SetAcceleratorKey(b, text ?? string.Empty));

    private static void DescribeHelp(Button button, string? key)
    {
        string? help = null;
        if (!string.IsNullOrEmpty(key))
        {
            help = ToolTip.GetTip(button) is string tip ? $"{tip} (Key {key})" : $"Key {key}";
        }

        Write(button, _hintHelpProperty, AutomationProperties.GetHelpText(button), help, AutomationProperties.SetHelpText);
    }

    // Sets one screen-reader text from the hint, unless the caller owns it, and remembers what was written.
    private static void Write(Button button, AttachedProperty<string?> written, string? current, string? text, Action<Button, string?> set)
    {
        if (IsCallers(current, button.GetValue(written)))
        {
            return;
        }

        set(button, text);
        _ = button.SetValue(written, text);
    }

    // Text that is there and that the hint did not write is the caller's.
    private static bool IsCallers(string? current, string? written) =>
        !string.IsNullOrEmpty(current) && !string.Equals(current, written, StringComparison.Ordinal);

    private void ShowBusy()
    {
        PseudoClasses.Set(":busy", IsBusy);
        CoerceValue(HotKeyProperty);

        if (ControlAutomationPeer.FromElement(this) is BusyButtonAutomationPeer peer)
        {
            peer.RaiseBusyChanged();
        }
    }
}
