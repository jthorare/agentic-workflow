using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Workflows.Http;

/// <summary>What a step of a workshop file is.</summary>
[JsonConverter(typeof(StrictEnumConverter<WorkshopStepKind>))]
public enum WorkshopStepKind
{
    /// <summary>Done when it ends with 0.</summary>
    [JsonStringEnumMemberName("command")]
    Command,

    /// <summary>Stays up, and is ready when its path answers.</summary>
    [JsonStringEnumMemberName("server")]
    Server,

    /// <summary>A native desktop app that stays up in its own window and stops the run when it exits.</summary>
    [JsonStringEnumMemberName("app")]
    App,
}
