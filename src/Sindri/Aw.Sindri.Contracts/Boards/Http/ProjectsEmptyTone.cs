using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>How the Projects page's sentence reads (#4588): a failure or a missing key the owner must fix, or a plain note about progress. A client styles the sentence by this, never by its wording.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProjectsEmptyTone>))]
public enum ProjectsEmptyTone
{
    /// <summary>Something is broken or needs the owner's action: the data is unavailable, or the Linear key is missing.</summary>
    [JsonStringEnumMemberName("error")]
    Error,

    /// <summary>Nothing is wrong: Linear is still syncing, there are no projects yet, or the owner leads none.</summary>
    [JsonStringEnumMemberName("note")]
    Note,
}
