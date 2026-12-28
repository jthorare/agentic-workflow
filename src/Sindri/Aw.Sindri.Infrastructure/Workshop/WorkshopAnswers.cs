using System.Globalization;
using System.Net;
using System.Net.NetworkInformation;

namespace Aw.Sindri.Infrastructure.Workshop;

/// <summary>Asks a server whether it is ready, and checks that only this computer can reach it.</summary>
internal static class WorkshopAnswers
{
    private static readonly HttpClient _http = new(new SocketsHttpHandler { UseProxy = false, UseCookies = false, AllowAutoRedirect = false, PooledConnectionLifetime = TimeSpan.Zero }) { Timeout = TimeSpan.FromSeconds(10) };

    /// <summary>The address of a path of a server.</summary>
    /// <param name="port">Its port.</param>
    /// <param name="path">The path.</param>
    /// <returns>The address.</returns>
    internal static Uri Address(int port, string path) => new(string.Create(CultureInfo.InvariantCulture, $"http://localhost:{port}{path}"));

    /// <summary>Whether the path answers with a page or a redirect.</summary>
    /// <param name="port">The server's port.</param>
    /// <param name="path">Its path.</param>
    /// <param name="cancellationToken">Cancels the request.</param>
    /// <returns>True for a status below 400.</returns>
    internal static async Task<bool> Ready(int port, string path, CancellationToken cancellationToken)
    {
        try
        {
            using var answer = await _http.GetAsync(Address(port, path), HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
            return (int)answer.StatusCode < 400;
        }
        catch (Exception e) when (e is HttpRequestException or IOException || (e is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return false;
        }
    }

    /// <summary>Whether something listens on the port for other computers too.</summary>
    /// <param name="port">The port.</param>
    /// <returns>True when it does.</returns>
    internal static bool Exposed(int port) => IPGlobalProperties.GetIPGlobalProperties().GetActiveTcpListeners()
        .Any(l => l.Port == port && !IPAddress.IsLoopback(l.Address.IsIPv4MappedToIPv6 ? l.Address.MapToIPv4() : l.Address));
}
