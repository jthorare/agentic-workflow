using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Sessions.Http;

/// <summary>Why a session is asking (collector spec §2).</summary>
[JsonConverter(typeof(StrictEnumConverter<AskingReason>))]
public enum AskingReason
{
    /// <summary>A tool needs the human's approval.</summary>
    [JsonStringEnumMemberName("approval")]
    Approval,

    /// <summary>The agent asked a question.</summary>
    [JsonStringEnumMemberName("input")]
    Input,

    /// <summary>The agent needs a login.</summary>
    [JsonStringEnumMemberName("auth")]
    Auth,
}
