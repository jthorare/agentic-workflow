using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>Which commit a run looked at.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofSide>))]
public enum ProofSide
{
    /// <summary>The commit before the repair: the check has to fail here.</summary>
    [JsonStringEnumMemberName("old")]
    Old = 1,

    /// <summary>The commit with the repair: the check has to pass here.</summary>
    [JsonStringEnumMemberName("new")]
    New = 2,
}
