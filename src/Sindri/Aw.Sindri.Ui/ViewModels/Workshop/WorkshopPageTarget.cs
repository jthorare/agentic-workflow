namespace Aw.Sindri.Ui.ViewModels.Workshop;

/// <summary>An app page to show in the Workshop, with an optional loopback proxy cookie bootstrap URL.</summary>
/// <param name="Url">The visible app URL shown in the address bar (e.g. FrontDoorUrl or direct step Url). Never contains a token.</param>
/// <param name="BootstrapUrl">Optional loopback proxy bootstrap URL ('/_sindri/bootstrap?token=...') navigated once per web view session to set the HttpOnly cookie.</param>
internal sealed record WorkshopPageTarget(string Url, string? BootstrapUrl = null);
