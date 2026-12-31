using Aw.Sindri.Contracts.Routes;

namespace Aw.Sindri.Ui.Api;

/// <summary>The remote access routes.</summary>
internal static class RemoteRoutes
{
    internal const string Status = SindriRoutes.RemoteStatus;
    internal const string On = SindriRoutes.RemoteOn;
    internal const string Off = SindriRoutes.RemoteOff;

    internal static string Revoke(string device) => "/sindri/remote/devices/" + Uri.EscapeDataString(device) + "/revoke";
}
