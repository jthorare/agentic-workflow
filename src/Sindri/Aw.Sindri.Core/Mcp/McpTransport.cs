namespace Aw.Sindri.Core.Mcp;

/// <summary>How a provider reaches Sindri.</summary>
public enum McpTransport
{
    /// <summary>Keep an existing HTTP registration. New entries use stdio.</summary>
    Default,

    /// <summary>Launch the reconnecting gateway.</summary>
    Stdio,

    /// <summary>Connect directly to the current loopback port.</summary>
    Http,
}
