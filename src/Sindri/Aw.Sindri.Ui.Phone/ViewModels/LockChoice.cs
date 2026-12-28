namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>One time the lock may wait.</summary>
/// <param name="Label">Its words.</param>
/// <param name="IsOn">True for the chosen one.</param>
/// <param name="Choose">What a tap does.</param>
internal sealed record LockChoice(string Label, bool IsOn, PhoneCommand Choose);
