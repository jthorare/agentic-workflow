namespace Aw.Sindri.Core.Workshop;

/// <summary>Owner-only loopback proxy front-door and cookie bootstrap handoff for an active workshop run.</summary>
/// <param name="FrontDoorUrl">The loopback reverse-proxy front-door URL. Never contains the proxy auth token.</param>
/// <param name="BootstrapUrl">The loopback proxy cookie bootstrap URL ('/_sindri/bootstrap?token=...'). Owner-only; never expose in run listings or logs.</param>
public sealed record WorkshopFrontDoor(string FrontDoorUrl, string BootstrapUrl);
