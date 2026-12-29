using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace Aw.Sindri.Ui.Phone.Views;

#pragma warning disable MA0182 // why: ChatView.axaml places it, which the analyzer cannot see
/// <summary>A message's caption. The side and the colour say that the message is yours, so a screen reader is told in words.</summary>
internal sealed class SpokenText : TextBlock
#pragma warning restore MA0182
{
    public static readonly StyledProperty<bool> IsYoursProperty = AvaloniaProperty.Register<SpokenText, bool>(nameof(IsYours));

    public bool IsYours
    {
        get => GetValue(IsYoursProperty);
        set => SetValue(IsYoursProperty, value);
    }

    protected override Type StyleKeyOverride => typeof(TextBlock);

    protected override AutomationPeer OnCreateAutomationPeer() => new Says(this);

    // why: a text's own peer says its text and nothing else, whatever AutomationProperties.Name holds
    private sealed class Says(SpokenText owner) : TextBlockAutomationPeer(owner)
    {
        protected override string? GetNameCore() => Owner is SpokenText { IsYours: true } yours ? yours.Text + ", is yours" : base.GetNameCore();
    }
}
