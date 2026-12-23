namespace Aw.Sindri.Ui.Api;

/// <summary>The answer of POST /sindri/remote/devices/{id}/revoke.</summary>
/// <param name="Closed">How many open connections of the device were closed.</param>
internal sealed record RemoteRevokedView(int Closed);
