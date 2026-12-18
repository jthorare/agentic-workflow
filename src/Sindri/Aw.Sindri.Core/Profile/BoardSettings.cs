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
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] BoardBabysitterSettings? Babysitter = null);
