using System.Text.Json.Serialization;
using Aw.Sindri.Contracts.Converters;

namespace Aw.Sindri.Contracts.Home.Http;

/// <summary>Where a question stands with the inbox triage (views.db 0021 'view_inbox_triage'); stored as its lower-case name.</summary>
[JsonConverter(typeof(StrictEnumConverter<TriageState>))]
public enum TriageState
{
    /// <summary>A low-risk question the owner-activated 'inbox-triage' workflow may answer.</summary>
    [JsonStringEnumMemberName("open")]
    Open,

    /// <summary>A high-risk question, or one the owner took back: the triage workflow never answers it.</summary>
    [JsonStringEnumMemberName("held")]
    Held,

    /// <summary>Answered: nothing is left to triage.</summary>
    [JsonStringEnumMemberName("settled")]
    Settled,
}
