using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>The conversation a recovered step goes on with (teams seam 4).</summary>
[JsonConverter(typeof(StrictEnumConverter<StepRecoveryConversation>))]
public enum StepRecoveryConversation
{
    /// <summary>The old one.</summary>
    [JsonStringEnumMemberName("same")]
    Same,

    /// <summary>A new one: the old conversation could not be opened.</summary>
    [JsonStringEnumMemberName("new")]
    New,
}
