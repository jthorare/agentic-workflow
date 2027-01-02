namespace Aw.Sindri.Contracts;

/// <summary>Why another Open should ask first.</summary>
/// <param name="Reason">The sentence the app asks.</param>
public sealed record LaunchConfirmView(string Reason);
