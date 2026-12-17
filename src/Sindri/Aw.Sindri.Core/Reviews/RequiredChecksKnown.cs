using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Reviews;

/// <summary>What a writer of a head's <see cref="ReviewSummary"/> knows about the PR's required checks (#5066); <see cref="ReviewSummary.RequiredOpenFor"/> turns it into <see cref="ReviewSummary.RequiredOpen"/>, and it is stored as <see cref="ReviewSummary.Known"/> (#5067).</summary>
[JsonConverter(typeof(JsonStringEnumConverter<RequiredChecksKnown>))]
public enum RequiredChecksKnown
{
    /// <summary>The project's settings name no check that applies: the row says "No required checks".</summary>
    [JsonStringEnumMemberName("noneNamed")]
    NoneNamed,

    /// <summary>The checks were decided on the head, with an open count.</summary>
    [JsonStringEnumMemberName("decided")]
    Decided,

    /// <summary>The checks couldn't be decided: a forge read failed, or an applying check needs the PR body or a tick, which only the PR page has. The stored count stays; with none the row says notRead.</summary>
    [JsonStringEnumMemberName("undecided")]
    Undecided,
}
