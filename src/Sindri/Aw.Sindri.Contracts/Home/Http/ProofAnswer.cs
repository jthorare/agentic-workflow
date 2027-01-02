using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What one run of a check says.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofAnswer>))]
public enum ProofAnswer
{
    /// <summary>Every step held.</summary>
    [JsonStringEnumMemberName("passed")]
    Passed = 1,

    /// <summary>The page was there, the steps could be made, and what the check expects did not show.</summary>
    [JsonStringEnumMemberName("failed")]
    Failed = 2,

    /// <summary>The run says nothing about the fault: the app crashed, the page did not answer, or a step could not be made.</summary>
    [JsonStringEnumMemberName("unknown")]
    Unknown = 3,
}
