using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>What the runs on both commits say together.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofVerdict>))]
public enum ProofVerdict
{
    /// <summary>The check failed every time on the old commit and passed every time on the new one.</summary>
    [JsonStringEnumMemberName("fixed")]
    Fixed = 1,

    /// <summary>The check failed every time on both commits.</summary>
    [JsonStringEnumMemberName("still-there")]
    StillThere = 2,

    /// <summary>The check passed every time on the old commit, so it doesn't show the fault and proves nothing.</summary>
    [JsonStringEnumMemberName("never-failed")]
    NeverFailed = 3,

    /// <summary>The runs on one commit don't agree.</summary>
    [JsonStringEnumMemberName("comes-and-goes")]
    ComesAndGoes = 4,

    /// <summary>A run said nothing, or runs are missing.</summary>
    [JsonStringEnumMemberName("cant-tell")]
    CantTell = 5,
}
