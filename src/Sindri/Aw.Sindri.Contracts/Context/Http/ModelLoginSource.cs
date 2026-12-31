using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Json;

namespace Aw.Sindri.Contracts.Context.Http;

/// <summary>
/// Where a session's model login comes from (sandbox spec SB18, owner decision Q2). The order is the strictness order: a Step may
/// ask for a stricter source than the profile gives and never a looser one, so <c>OwnerCopy</c> is lower than <c>SeparateLogin</c>.
/// The launcher's stricter-of merge is SB-1/SB-5a; this is the vocabulary.
/// </summary>
[JsonConverter(typeof(StrictEnumConverter<ModelLoginSource>))]
public enum ModelLoginSource
{
    /// <summary>The owner's own login: the agent home read-only with a named write set and a per-launch 0600 copy of the login (the default).</summary>
    [JsonStringEnumMemberName("owner-copy")]
    OwnerCopy = 0,

    /// <summary>A login only Steps use, made once with 'sindri sandbox login'; none of the owner's agent home is bound.</summary>
    [JsonStringEnumMemberName("separate-login")]
    SeparateLogin = 1,
}
