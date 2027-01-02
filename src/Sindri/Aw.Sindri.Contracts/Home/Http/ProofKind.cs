using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>How Sindri collected this proof.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofKind>))]
public enum ProofKind
{
    /// <summary>A check that ran on the old and the new commit.</summary>
    [JsonStringEnumMemberName("fixCheck")]
    FixCheck,

    /// <summary>A pack of comparisons for one commit.</summary>
    [JsonStringEnumMemberName("verificationPack")]
    VerificationPack,
}
