using System.Text.Json.Serialization;

namespace Aw.CodeIndex.Core.Similarity;

/// <summary>What a duplicate repeats: product code or a test (issue 4928).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<DuplicateKind>))]
public enum DuplicateKind
{
    /// <summary>The new symbol is product code.</summary>
    [JsonStringEnumMemberName("logic")]
    Logic,

    /// <summary>The new symbol is in a test file.</summary>
    [JsonStringEnumMemberName("test")]
    Test,
}
