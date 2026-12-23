namespace Aw.Sindri.Ui.Phone.Platform;

/// <summary>Another place where this phone's key may be: an account, a machine or a Sindri install that a saved computer stood for or that answered under its name.</summary>
/// <param name="User">The login name the key was written for.</param>
/// <param name="Host">The host the phone connected to.</param>
/// <param name="Install">The Sindri install there, or null when only the account or the machine tells it apart.</param>
/// <param name="Fingerprint">The machine's old SHA-256 fingerprint, or null.</param>
public sealed record KeyLeft(string User, string Host, string? Install = null, string? Fingerprint = null);
