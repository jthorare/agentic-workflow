using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Workshop;

/// <summary>What a step of a workshop file is.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WorkshopStepKind>))]
public enum WorkshopStepKind
{
    /// <summary>Done when it ends with 0.</summary>
    [JsonStringEnumMemberName("command")]
    Command,

    /// <summary>Stays up, and is ready when its path answers.</summary>
    [JsonStringEnumMemberName("server")]
    Server,
}
