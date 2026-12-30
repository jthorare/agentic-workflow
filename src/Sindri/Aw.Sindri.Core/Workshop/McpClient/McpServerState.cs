namespace Aw.Sindri.Core.Workshop.McpClient;

/// <summary>Approval lifecycle state of a discovered repository MCP server.</summary>
public enum McpServerState
{
    /// <summary>Discovered statically from configuration files; never spawned or contacted.</summary>
    Discovered = 0,

    /// <summary>Explicitly approved by a person for its exact fingerprint.</summary>
    Approved = 1,

    /// <summary>Approved and currently connected.</summary>
    Connected = 2,

    /// <summary>Approval revoked; must be re-approved before any connection.</summary>
    Revoked = 3,
}
