using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>A PR's review state on a board card, from each reviewer's latest verdict.</summary>
[JsonConverter(typeof(StrictEnumConverter<BoardReview>))]
public enum BoardReview
{
    /// <summary>No verdict and no review requested.</summary>
    [JsonStringEnumMemberName("none")]
    None,

    /// <summary>A review is requested and no verdict is in.</summary>
    [JsonStringEnumMemberName("waiting")]
    Waiting,

    /// <summary>A reviewer asked for changes.</summary>
    [JsonStringEnumMemberName("changes_requested")]
    ChangesRequested,

    /// <summary>A reviewer approved and none asked for changes.</summary>
    [JsonStringEnumMemberName("approved")]
    Approved,
}
