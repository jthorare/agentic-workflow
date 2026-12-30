using System.Globalization;
using System.Text.Json;
using Aw.Kernel;
using Aw.Kernel.Json;
using Aw.Sindri.Core;
using Aw.Sindri.Core.Workshop.McpClient;

namespace Aw.Sindri.Infrastructure.Workshop.McpClient;

/// <summary>File-backed store for per-server outbound MCP approvals and SHA-256 tool schema digest pins (stores zero secrets).</summary>
internal sealed class McpServerApprovalStore : IMcpServerApprovalStore, IDisposable
{
    private static readonly JsonSerializerOptions _jsonOptions = AwJson.CreateOptions(WorkshopMcpJsonContext.Default, indented: true);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly string _filePath;

    internal McpServerApprovalStore(string sindriHome)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sindriHome);
        _filePath = Path.Combine(sindriHome, "workshop", "mcp-approvals.json");
    }

    public async ValueTask<Result<McpServerApproval?>> Get(string serverName, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return loaded.Error;
            }

            return loaded.Value.TryGetValue(serverName, out var found) ? found : null;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<Result<IReadOnlyList<McpServerApproval>>> List(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
            return loaded.IsError
                ? loaded.Error
                : loaded.Value.Values.OrderBy(static s => s.ServerName, StringComparer.Ordinal).ToArray();
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<Result<McpServerApproval>> ApproveServer(DiscoveredMcpServer server, DateTimeOffset approvedAt, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(server);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return loaded.Error;
            }

            var fingerprint = McpServerFingerprint.Compute(server);
            var pinned = loaded.Value.TryGetValue(server.Name, out var prev) && string.Equals(prev.ServerFingerprint, fingerprint, StringComparison.Ordinal)
                ? prev.PinnedTools
                : new Dictionary<string, McpPinnedTool>(StringComparer.Ordinal);
            var approval = new McpServerApproval(server.Name, fingerprint, approvedAt, pinned);
            loaded.Value[server.Name] = approval;
            var saved = await SaveAsync(loaded.Value, cancellationToken).ConfigureAwait(false);
            return saved.IsError ? saved.Error : approval;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<Result<McpServerApproval>> PinTool(string serverName, McpToolDefinition tool, DateTimeOffset approvedAt, string? canonicalOp, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(tool);
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return loaded.Error;
            }

            if (!loaded.Value.TryGetValue(serverName, out var existing))
            {
                return SindriErrors.WorkshopMcpUnapproved.With($"approve MCP server '{serverName}' before pinning tool '{tool.Name}'");
            }

            var updatedPins = new Dictionary<string, McpPinnedTool>(existing.PinnedTools, StringComparer.Ordinal)
            {
                [tool.Name] = new(tool.Name, tool.SchemaDigest, approvedAt, canonicalOp),
            };
            var updated = existing with { PinnedTools = updatedPins };
            loaded.Value[serverName] = updated;
            var saved = await SaveAsync(loaded.Value, cancellationToken).ConfigureAwait(false);
            return saved.IsError ? saved.Error : updated;
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public async ValueTask<Result<Unit>> Revoke(string serverName, CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var loaded = await LoadAsync(cancellationToken).ConfigureAwait(false);
            if (loaded.IsError)
            {
                return loaded.Error;
            }

            _ = loaded.Value.Remove(serverName);
            return await SaveAsync(loaded.Value, cancellationToken).ConfigureAwait(false);
        }
        finally
        {
            _ = _gate.Release();
        }
    }

    public void Dispose() => _gate.Dispose();

    private async ValueTask<Result<Dictionary<string, McpServerApproval>>> LoadAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new Dictionary<string, McpServerApproval>(StringComparer.Ordinal);
        }

        try
        {
            var bytes = await File.ReadAllBytesAsync(_filePath, cancellationToken).ConfigureAwait(false);
            var parsed = AwJson.Deserialize<McpApprovalsDocument>(bytes, _jsonOptions);
            if (parsed.IsError || parsed.Value.Version != 1)
            {
                return SindriErrors.WorkshopApprovalsUnusable.With("MCP approvals file has an unsupported format");
            }

            var map = new Dictionary<string, McpServerApproval>(StringComparer.Ordinal);
            foreach (var row in parsed.Value.Servers)
            {
                var pins = row.PinnedTools.ToDictionary(
                    static p => p.ToolName,
                    static p => new McpPinnedTool(p.ToolName, p.PinnedSchemaDigest, p.ApprovedAt, p.CanonicalOp),
                    StringComparer.Ordinal);
                map[row.ServerName] = new McpServerApproval(row.ServerName, row.ServerFingerprint, row.ApprovedAt, pins);
            }

            return map;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            return SindriErrors.WorkshopApprovalsUnusable.With($"MCP approvals file could not be read: {e.Message}");
        }
    }

    private async ValueTask<Result<Unit>> SaveAsync(Dictionary<string, McpServerApproval> map, CancellationToken cancellationToken)
    {
        try
        {
            var dir = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrEmpty(dir))
            {
                OwnerOnly.EnsureDirectory(dir);
            }

            var rows = map.Values
                .OrderBy(static s => s.ServerName, StringComparer.Ordinal)
                .Select(static s => new McpApprovalRow(
                    s.ServerName,
                    s.ServerFingerprint,
                    s.ApprovedAt,
                    [.. s.PinnedTools.Values.OrderBy(static p => p.ToolName, StringComparer.Ordinal)
                        .Select(static p => new McpPinnedToolRow(p.ToolName, p.PinnedSchemaDigest, p.ApprovedAt, p.CanonicalOp))]))
                .ToArray();
            var json = AwJson.Serialize(new McpApprovalsDocument(1, rows), _jsonOptions);
            var temp = string.Create(CultureInfo.InvariantCulture, $"{_filePath}.{Environment.ProcessId}.tmp");
            await File.WriteAllBytesAsync(temp, json, cancellationToken).ConfigureAwait(false);
            File.Move(temp, _filePath, overwrite: true);
            return Unit.Value;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return SindriErrors.WorkshopApprovalsUnusable.With($"MCP approvals file could not be written: {e.Message}");
        }
    }
}
