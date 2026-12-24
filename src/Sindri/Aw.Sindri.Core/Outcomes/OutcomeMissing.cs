using System.Text.Json.Serialization;
using Aw.Sindri.Core.Json;

namespace Aw.Sindri.Core.Outcomes;

/// <summary>Why the events up to a cutoff were not all read (issue 5262). Any one of these makes an <see cref="OutcomeResult"/> incomplete.</summary>
[JsonConverter(typeof(StrictEnumConverter<OutcomeMissing>))]
public enum OutcomeMissing
{
    /// <summary>A page of ledger events at or below the cutoff could not be read.</summary>
    [JsonStringEnumMemberName("ledgerPage")]
    LedgerPage = 1,

    /// <summary>The read stopped before the cutoff because its time or batch budget ran out.</summary>
    [JsonStringEnumMemberName("scanBudget")]
    ScanBudget,
}
