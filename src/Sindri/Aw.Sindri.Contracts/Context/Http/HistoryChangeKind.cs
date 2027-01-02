using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>What kind of landed change a history entry is.</summary>
[JsonConverter(typeof(StrictEnumConverter<HistoryChangeKind>))]
public enum HistoryChangeKind
{
    /// <summary>A merge commit.</summary>
    [JsonStringEnumMemberName("merge")]
    Merge,

    /// <summary>Any other commit, a squash included.</summary>
    [JsonStringEnumMemberName("commit")]
    Commit,
}
