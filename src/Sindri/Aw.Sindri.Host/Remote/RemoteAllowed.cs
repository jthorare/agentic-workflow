namespace Aw.Sindri.Host.Remote;

/// <summary>Endpoint metadata that opens a route to a paired device without a row in <see cref="Aw.Sindri.Core.Remote.RemoteScope"/>: for a route outside the catalog and the read list.</summary>
internal sealed class RemoteAllowed
{
    private RemoteAllowed()
    {
    }

    /// <summary>The one instance.</summary>
    internal static RemoteAllowed Instance { get; } = new();
}
