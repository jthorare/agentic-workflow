using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.Missions;

/// <summary>What a mission must change, before and after.</summary>
/// <param name="Metric">What is measured.</param>
/// <param name="Baseline">Its value before.</param>
/// <param name="Target">Its value after.</param>
/// <param name="Kind">Who can decide it.</param>
/// <param name="DisplayCheckHint">The packet's words on how to check it. It is text to show and never runs: a packet is written by agents, and only the board's own proof command runs.</param>
/// <param name="Audit">The part of the post-ship audit it is, or null for a criterion of the mission's own.</param>
[JsonUnmappedMemberHandling(JsonUnmappedMemberHandling.Disallow)]
public sealed record MissionProofCriterion(string Metric, string Baseline, string Target, MissionProofKind Kind,
    string? DisplayCheckHint = null, MissionAuditPart? Audit = null);
