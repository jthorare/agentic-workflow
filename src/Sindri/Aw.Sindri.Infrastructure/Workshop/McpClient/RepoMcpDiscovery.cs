using System.Text;
using Aw.Kernel;
using Aw.Sindri.Core.Workshop.McpClient;

namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>Read-only discovery of repository and harness MCP configs with zero pre-approval subprocess spawns, symlink containment, and bounded file reads.</summary>
internal sealed class RepoMcpDiscovery : IRepoMcpDiscovery
{
    /// <summary>Maximum bytes read from any single MCP config file (256 KiB).</summary>
    internal const int MaxConfigBytes = 262_144;

    public async ValueTask<Result<RepoMcpDiscoveryResult>> Discover(string repoRoot, string? homeDirectory, CancellationToken cancellationToken)
    {
        var acc = new DiscoveryAccumulator();
        if (!string.IsNullOrWhiteSpace(repoRoot))
        {
            var repoConfig = Path.Combine(repoRoot, ".mcp.json");
            await ReadJsonIfSafeAsync(repoConfig, confinedRoot: repoRoot, "repo", acc, cancellationToken).ConfigureAwait(false);
        }

        if (!string.IsNullOrWhiteSpace(homeDirectory))
        {
            await ReadJsonIfSafeAsync(Path.Combine(homeDirectory, ".claude.json"), confinedRoot: null, "claude", acc, cancellationToken).ConfigureAwait(false);
            await ReadJsonIfSafeAsync(Path.Combine(homeDirectory, ".gemini", "config", "mcp_config.json"), confinedRoot: null, "gemini", acc, cancellationToken).ConfigureAwait(false);
            await ReadCodexIfSafeAsync(Path.Combine(homeDirectory, ".codex", "config.toml"), acc, cancellationToken).ConfigureAwait(false);
        }

        return McpConfigParser.FinalizeResult(acc.Servers, acc.Secrets);
    }

    private static async Task ReadJsonIfSafeAsync(string path, string? confinedRoot, string source, DiscoveryAccumulator acc, CancellationToken cancellationToken)
    {
        var text = await ReadBoundedFileAsync(path, confinedRoot, cancellationToken).ConfigureAwait(false);
        if (text is not null)
        {
            McpConfigParser.ParseJson(source, text, acc.Servers, acc.Secrets);
        }
    }

    private static async Task ReadCodexIfSafeAsync(string path, DiscoveryAccumulator acc, CancellationToken cancellationToken)
    {
        var text = await ReadBoundedFileAsync(path, confinedRoot: null, cancellationToken).ConfigureAwait(false);
        if (text is not null)
        {
            McpConfigParser.ParseCodexToml(text, acc.Servers);
        }
    }

    private static async Task<string?> ReadBoundedFileAsync(string path, string? confinedRoot, CancellationToken cancellationToken)
    {
        if (!TryValidateRegularFile(path, confinedRoot, out var resolved))
        {
            return null;
        }

        try
        {
            var stream = new FileStream(resolved, FileMode.Open, FileAccess.Read, FileShare.Read, bufferSize: 4096, useAsync: true);
            await using (stream.ConfigureAwait(false))
            {
                if (!stream.CanSeek || stream.Length > MaxConfigBytes)
                {
                    return null;
                }

                return await ReadUpToLimitAsync(stream, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    private static bool TryValidateRegularFile(string path, string? confinedRoot, out string resolved)
    {
        resolved = string.Empty;
        try
        {
            if (RealPath.Of(path) is not { } target || !File.Exists(target))
            {
                return false;
            }

            if (confinedRoot is not null && !IsInsideRoot(target, confinedRoot))
            {
                return false;
            }

            var attrs = File.GetAttributes(target);
            if ((attrs & (FileAttributes.Directory | FileAttributes.Device | FileAttributes.ReparsePoint)) != FileAttributes.None)
            {
                return false;
            }

            resolved = target;
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool IsInsideRoot(string resolvedFile, string root)
    {
        if (RealPath.Of(root) is not { } realRoot)
        {
            return false;
        }

        var prefix = Path.TrimEndingDirectorySeparator(realRoot) + Path.DirectorySeparatorChar;
        return resolvedFile.StartsWith(prefix, StringComparison.Ordinal);
    }

    private static async Task<string?> ReadUpToLimitAsync(FileStream stream, CancellationToken cancellationToken)
    {
        var buffer = new byte[MaxConfigBytes + 1];
        var total = 0;
        while (total < buffer.Length)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(total, buffer.Length - total), cancellationToken).ConfigureAwait(false);
            if (read == 0)
            {
                break;
            }

            total += read;
        }

        return total > MaxConfigBytes ? null : Encoding.UTF8.GetString(buffer, 0, total);
    }

    private sealed class DiscoveryAccumulator
    {
        public List<DiscoveredMcpServer> Servers { get; } = [];

        public Dictionary<string, string> Secrets { get; } = new(StringComparer.Ordinal);
    }
}
