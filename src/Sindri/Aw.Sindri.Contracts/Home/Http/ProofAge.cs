using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Whether a proof still speaks for its card.</summary>
[JsonConverter(typeof(StrictEnumConverter<ProofAge>))]
public enum ProofAge
{
    /// <summary>The check and the commit are the ones it ran with.</summary>
    [JsonStringEnumMemberName("current")]
    Current = 1,

    /// <summary>The card has a newer commit.</summary>
    [JsonStringEnumMemberName("commit-changed")]
    CommitChanged = 2,

    /// <summary>The check was changed, so it starts over.</summary>
    [JsonStringEnumMemberName("check-changed")]
    CheckChanged = 3,

    /// <summary>The card's commit can't be read, so nobody can say.</summary>
    [JsonStringEnumMemberName("commit-unknown")]
    CommitUnknown = 4,
}
