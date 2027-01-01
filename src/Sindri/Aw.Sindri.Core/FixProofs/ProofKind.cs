using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.FixProofs;

/// <summary>How Sindri collected this proof.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofKind>))]
public enum ProofKind
{
    /// <summary>Fix Check.</summary>
    [JsonStringEnumMemberName("fixCheck")]
    FixCheck,

    /// <summary>Verification Pack.</summary>
    [JsonStringEnumMemberName("verificationPack")]
    VerificationPack,
}
