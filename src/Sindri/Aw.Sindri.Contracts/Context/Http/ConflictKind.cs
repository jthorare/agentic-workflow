using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>How two items disagree.</summary>
[JsonConverter(typeof(StrictEnumConverter<ConflictKind>))]
public enum ConflictKind
{
    /// <summary>A decision replaces an earlier one.</summary>
    [JsonStringEnumMemberName("supersedes")]
    Supersedes,

    /// <summary>A decision disagrees with a cited record (intent against intent, or a decision citing a file that implements something else, S-CF).</summary>
    [JsonStringEnumMemberName("contradicts")]
    Contradicts,
}
