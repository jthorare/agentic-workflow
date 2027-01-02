using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>How a session gets GitHub access (sandbox spec §3.4).</summary>
[JsonConverter(typeof(StrictEnumConverter<GithubCredentials>))]
public enum GithubCredentials
{
    /// <summary>No GitHub access; Sindri pushes host-side (the default).</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>The 1 h agent GitHub App token (SB-7).</summary>
    [JsonStringEnumMemberName("agent-app")]
    AgentApp,

    /// <summary>The profile's 'context.sources.github.token' secret pointer, resolved host-side and handed to shims via the launch token file.</summary>
    [JsonStringEnumMemberName("profile-token")]
    ProfileToken,
}
