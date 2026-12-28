namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One answer's button.</summary>
/// <param name="Label">The words Sindri serves.</param>
/// <param name="IsYes">True when the answer lets something happen: it asks for the phone's owner first.</param>
/// <param name="Send">Sends it.</param>
internal sealed record NeedsYouChoice(string Label, bool IsYes, PhoneCommand Send);
