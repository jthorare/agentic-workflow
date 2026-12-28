namespace Aw.Sindri.Ui.Api;

/// <summary>The remote access routes.</summary>
internal static class RemoteRoutes
{
    internal const string Status = "/sindri/remote";
    internal const string On = "/sindri/remote/on";
    internal const string Off = "/sindri/remote/off";

    internal static string Revoke(string device) => "/sindri/remote/devices/" + Uri.EscapeDataString(device) + "/revoke";
}
