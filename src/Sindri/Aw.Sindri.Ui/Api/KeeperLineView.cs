namespace Aw.Sindri.Ui.Api;

/// <summary>One state line of 'sindri remote connect --json': the host, where its tunnel stands, and why when it needs the person. Members the app doesn't know are ignored.</summary>
/// <param name="Host">The ssh host.</param>
/// <param name="Phase">disconnected, connecting, connected, reconnecting or needsYou.</param>
/// <param name="LocalPort">The loopback port while connected.</param>
/// <param name="Code">The error code, if any.</param>
/// <param name="Reason">The error's text, if any.</param>
internal sealed record KeeperLineView(string? Host, string? Phase, int? LocalPort, string? Code, string? Reason);
