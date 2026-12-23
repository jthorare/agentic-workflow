namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One button of a failure screen.</summary>
/// <param name="Label">Its words.</param>
/// <param name="Action">What it does.</param>
/// <param name="Look">How it looks.</param>
internal sealed record FailureButton(string Label, FailureAction Action, ButtonLook Look = ButtonLook.Primary);
