using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Profile;

/// <summary>The profile's top-level 'boards:' block (boards spec, D14, #5249, PR 6). Left out of the canonical JSON when absent, so a profile without it keeps its hash.</summary>
/// <param name="PrSync">Which open PRs the boards' open-PR radar shows, and when one counts as stale.</param>
/// <param name="Triage">On-call Linear triage and assignee auto-start settings.</param>
/// <param name="Babysitter">PR babysitter automation guardrails, including the pinned reviewer allowlist.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record BoardSettings(
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BoardPrSyncSettings? PrSync = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BoardTriageSettings? Triage = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BoardBabysitterSettings? Babysitter = null)
{
    /// <summary>GitHub logins, besides the repo's writers, whose issue text a workflow may read (issue 6181); a GitHub App is named as <c language="text">name[bot]</c>. Case is ignored.</summary>
    // why a property: a new positional member changes the public constructor
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public IReadOnlyList<string>? TrustedIssueAuthors { get; init; }

    /// <summary>How many agents of board cards may work at a time on this computer before a column's next one is queued; 0 or absent is no limit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxConcurrentAgents { get; init; }

    /// <summary>How many sessions of board cards may be open at a time on this computer, the idle ones too, before a column's next one is queued; 0 or absent is no limit.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public int? MaxOpenAgents { get; init; }

    /// <summary>How busy this computer may be before a column's next agent waits; the defaults hold when absent.</summary>
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public BoardHostPressureSettings? HostPressure { get; init; }
}
