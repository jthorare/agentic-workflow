using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Asks a server whether it is ready; and says where programs listen.</summary>
internal static class WorkshopAnswers
{
    private static readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.Zero }) { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>The address of a path of a server.</summary>
    /// <param name="address">Where its own process listens; null while that isn't known.</param>
    /// <param name="port">Its port.</param>
    /// <param name="path">The path.</param>
    /// <returns>The address.</returns>
    internal static Uri Address(IPAddress? address, int port, string path)
    {
        var text = address?.ToString() ?? "localhost";
        var host = text.Contains(':', StringComparison.Ordinal) ? $"[{text}]" : text;
        return new Uri(string.Create(CultureInfo.InvariantCulture, $"http://{host}:{port}{path}"));
    }

    /// <summary>What a page answers with. Falls back from 127.0.0.1 to ::1 when IPv4 refuses (matching Clawban's worlds_probe).</summary>
    /// <param name="page">Its address.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>The HTTP status; a server is ready below 400. Null without an answer.</returns>
    internal static async Task<int?> Status(Uri page, CancellationToken cancellationToken)
    {
        var first = await ProbeOnce(page, cancellationToken).ConfigureAwait(false);
        if (first is not null || !string.Equals(page.Host, "127.0.0.1", StringComparison.Ordinal))
        {
            return first;
        }

        var v6 = Address(IPAddress.IPv6Loopback, page.Port, page.PathAndQuery);
        return await ProbeOnce(v6, cancellationToken).ConfigureAwait(false);
    }

    private static async Task<int?> ProbeOnce(Uri page, CancellationToken cancellationToken)
    {
        try
        {
            using var answer = await _http.GetAsync(page, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            return (int)answer.StatusCode;
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }

    /// <summary>Where any program of this computer listens on a port, from the system's own list.</summary>
    /// <param name="port">The port.</param>
    /// <returns>The addresses, or null when the list can't be read.</returns>
    internal static IReadOnlyList<IPAddress>? Open(int port)
    {
        try
        {
            return [.. IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners().Where(l => l.Port == port).Select(static l => Plain(l.Address))];
        }
        catch (NetworkInformationException)
        {
            return null;
        }
    }

    /// <summary>One spelling for one address: IPv4 written as IPv6 is IPv4, and "every address" is the same in both.</summary>
    /// <param name="address">The address.</param>
    /// <returns>The address.</returns>
    internal static IPAddress Plain(IPAddress address) => address.IsIPv4MappedToIPv6 ? address.MapToIPv4() : address.Equals(IPAddress.IPv6Any) ? IPAddress.Any : address;
}
