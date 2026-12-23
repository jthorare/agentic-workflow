namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>A failure screen's button with its tap.</summary>
/// <param name="Button">The button.</param>
/// <param name="Tap">What it does.</param>
internal sealed record FailureChoice(FailureButton Button, PhoneCommand Tap)
{
    /// <summary>Gets its words.</summary>
    public string Label => Button.Label;

    /// <summary>Gets a value indicating whether it is the next step.</summary>
    public bool IsPrimary => Button.Look == ButtonLook.Primary;

    /// <summary>Gets a value indicating whether it is text only.</summary>
    public bool IsQuiet => Button.Look == ButtonLook.Quiet;
}
