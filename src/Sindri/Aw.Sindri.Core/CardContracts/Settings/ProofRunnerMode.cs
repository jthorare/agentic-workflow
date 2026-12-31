using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.CardContracts.Settings;

/// <summary>Where the pinned command reports its results.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofRunnerMode>))]
public enum ProofRunnerMode
{
    /// <summary>Cli Stdout.</summary>
    [JsonStringEnumMemberName("cliStdout")]
    CliStdout,

    /// <summary>Ui Evidence Pack.</summary>
    [JsonStringEnumMemberName("uiEvidencePack")]
    UiEvidencePack,

    /// <summary>Ui Driver Pack.</summary>
    [JsonStringEnumMemberName("uiDriverPack")]
    UiDriverPack,
}
