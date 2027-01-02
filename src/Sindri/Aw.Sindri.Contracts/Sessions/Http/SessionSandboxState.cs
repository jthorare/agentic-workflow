using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>Whether a sandboxed session's details can be read.</summary>
[JsonConverter(typeof(StrictEnumConverter<SessionSandboxState>))]
public enum SessionSandboxState
{
    /// <summary>The plan file reads.</summary>
    [JsonStringEnumMemberName("on")]
    On,

    /// <summary>The launch was sandboxed but its plan file does not read: "details unavailable".</summary>
    [JsonStringEnumMemberName("unavailable")]
    Unavailable,
}
