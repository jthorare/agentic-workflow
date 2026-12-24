using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Home;

/// <summary>How much waits on a Home row (issue 5250): the Home read filters by it.</summary>
[JsonConverter(typeof(StrictEnumConverter<HomeUrgency>))]
public enum HomeUrgency
{
    /// <summary>Work is stopped until the owner acts: a run, a session or a lane waits on the answer.</summary>
    [JsonStringEnumMemberName("blocking")]
    Blocking,

    /// <summary>The owner is asked and nothing is stopped yet.</summary>
    [JsonStringEnumMemberName("waiting")]
    Waiting,

    /// <summary>It can wait: nothing and nobody is held up.</summary>
    [JsonStringEnumMemberName("later")]
    Later,
}
