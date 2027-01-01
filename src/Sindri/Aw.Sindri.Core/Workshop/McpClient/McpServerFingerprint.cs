using System.Security.Cryptography;
using System.Text;

namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Computes the SHA-256 fingerprint that binds a server approval to its exact transport, command, args, env keys, and URL.</summary>
public static class McpServerFingerprint
{
    /// <summary>Computes the lowercase SHA-256 hex fingerprint for <paramref name="server"/>.</summary>
    /// <param name="server">The server metadata.</param>
    /// <returns>64-character lowercase hex SHA-256 digest.</returns>
    public static string Compute(DiscoveredMcpServer server)
    {
        ArgumentNullException.ThrowIfNull(server);
        var transport = server.Transport == McpTransportKind.Http ? "http" : "stdio";
        var args = string.Join('\x1f', server.Args);
        var envKeys = string.Join(',', server.EnvKeys);
        var authFlag = server.AuthConfigured ? "1" : "0";
        var material = $"{transport}\0{server.Command}\0{args}\0{envKeys}\0{server.Url}\0{authFlag}";
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(material)));
    }
}
