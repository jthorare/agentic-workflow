using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Boards.Http;

/// <summary>Where the pinned command reports its results.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofRunnerMode>))]
public enum ProofRunnerMode
{
    /// <summary>On its standard output.</summary>
    [JsonStringEnumMemberName("cliStdout")]
    CliStdout,

    /// <summary>In a pack that ui-evidence wrote.</summary>
    [JsonStringEnumMemberName("uiEvidencePack")]
    UiEvidencePack,

    /// <summary>In a pack that the UI driver wrote.</summary>
    [JsonStringEnumMemberName("uiDriverPack")]
    UiDriverPack,
}
