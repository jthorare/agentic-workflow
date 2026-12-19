namespace Aw.Sindri.Ui.Api;

/// <summary>One host of 'sindri remote list --json'. Members the app doesn't know are ignored.</summary>
/// <param name="Host">The ssh host.</param>
/// <param name="Phase">Where its tunnel stands.</param>
/// <param name="Target">What ssh resolves it to.</param>
/// <param name="LocalPort">The loopback port while connected.</param>
/// <param name="Paired">True when this computer holds a device token for it.</param>
/// <param name="Code">The error code, if any.</param>
/// <param name="Reason">The error's text, if any.</param>
internal sealed record RemoteHostView(string? Host, string? Phase, string? Target, int? LocalPort, bool? Paired, string? Code, string? Reason);
