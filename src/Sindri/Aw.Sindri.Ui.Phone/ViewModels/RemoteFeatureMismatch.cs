using System.Net;

namespace Aw.Sindri.Ui.Phone.ViewModels;

/// <summary>Only for a new route missing on the paired host. A missing item on a supported route has its own message.</summary>
internal static class RemoteFeatureMismatch
{
    internal static string? Message(HttpStatusCode? status, string? code, string computer, string feature) =>
        status == HttpStatusCode.NotFound || string.Equals(code, "SND-AUTH-002", StringComparison.Ordinal)
            ? $"Update Sindri on {computer} to use {feature}."
            : null;
}
