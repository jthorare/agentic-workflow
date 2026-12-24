using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Sandbox;

/// <summary>Whether launches are confined in the sandbox or run unconfined on the host.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SandboxMode>))]
public enum SandboxMode
{
    /// <summary>Confine launches in the platform sandbox (default).</summary>
    [JsonStringEnumMemberName("enforce")]
    Enforce,

    /// <summary>Launch sessions directly in their worktree without sandbox confinement or isolated login stripping.</summary>
    [JsonStringEnumMemberName("off")]
    Off,
}
