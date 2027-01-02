using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Sandbox.Http;

/// <summary>Whether the agent CLI's own sandbox ran inside Sindri's, resolved for one launch (a ‘SandboxSummary’ describes the plan, so it is never 'auto').</summary>
[JsonConverter(typeof(StrictEnumConverter<InnerState>))]
public enum InnerState
{
    /// <summary>The CLI's own sandbox is on.</summary>
    [JsonStringEnumMemberName("on")]
    On,

    /// <summary>The CLI's own sandbox is off.</summary>
    [JsonStringEnumMemberName("off")]
    Off,
}
