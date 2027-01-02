using System.Text.Json.Serialization;

namespace Aw.Sindri.Contracts.Home;

/// <summary>What a decision asks, as GET /sindri/home/rows/{id} serves it (issue 5251).</summary>
public sealed record HomeAskView(
    string Decision,
    string? Observed,
    IReadOnlyList<string> Options,
    bool TakesText,
    string? Recommended,
    string? Tradeoff,
    IReadOnlyList<string> Proof,
    string? Log,
    string? Default,
    DateTimeOffset? ExpiresAt,
    HomeAskTargetView Target,
    IReadOnlyList<HomeAskEffectView> Effects,
    HomeAskExpectView Expect,
    string? CannotAnswer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomeClarificationView? Clarification = null);
