using Aw.Sindri.Core.Commands;
using Aw.Sindri.Core.Remote;

namespace Aw.Sindri.Host.Remote;

/// <summary>
/// Which mapped routes a paired device reaches (boards PR 13; issue 5561): an allow list. A GET is open when <see cref="RemoteScope.Reads"/> names its pattern;
/// a write is open when a catalog row on that method and route has an action <see cref="RemoteScope.Allows"/>; a route carrying <see cref="RemoteAllowed"/>
/// is open. Every other route, one added tomorrow included, is refused with SND-AUTH-002 before its handler runs.
/// </summary>
/// <param name="catalog">The command catalog.</param>
internal sealed class RemoteRoutes(ICommandCatalog catalog)
{
    private readonly HashSet<string> _writes = new(
        catalog.Rows.Where(static row => RemoteScope.Allows(row.Action)).Select(static row => row is { Method: { } method, Route: { } route } ? Key(method, route) : null).OfType<string>(),
        StringComparer.Ordinal);

    /// <summary>Whether a paired device may call <paramref name="endpoint"/> with <paramref name="method"/>.</summary>
    /// <param name="endpoint">The endpoint routing matched, or null when no route matched.</param>
    /// <param name="method">The request's method.</param>
    /// <returns>True when the route is open to a paired device.</returns>
    internal bool Allows(Endpoint? endpoint, string method)
    {
        if (endpoint is null)
        {
            return false;
        }

        if (endpoint.Metadata.GetMetadata<RemoteAllowed>() is not null)
        {
            return true;
        }

        if ((endpoint as RouteEndpoint)?.RoutePattern.RawText is not { } pattern)
        {
            return false;
        }

        return HttpMethods.IsGet(method) || HttpMethods.IsHead(method) ? RemoteScope.AllowsRead(pattern) : _writes.Contains(Key(method, pattern));
    }

    private static string Key(string method, string route) => method.ToUpperInvariant() + " " + RemoteScope.NormalizeRoute(route);
}
