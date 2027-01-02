namespace Aw.Sindri.Contracts;

/// <summary>The answer of POST /sindri/remote/devices/{id}/revoke.</summary>
/// <param name="Closed">How many open connections of the device were closed.</param>
public sealed record RemoteRevokedView(int Closed);
