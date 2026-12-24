using System.Text.Json.Serialization;

namespace Aw.Sindri.Core.HomeReads;

/// <summary>
/// What a person needs to settle one decision without leaving Home (issue 5251). A field its source does not have is null or empty, never made up. Nothing is picked for the person:
/// <paramref name="Recommended"/> is what the asker recommends, shown as such. <paramref name="Effects"/> say what each action would do and to what, before anything is sent.
/// </summary>
/// <param name="Decision">The decision asked for, whole.</param>
/// <param name="Observed">The behaviour that was seen and led to the question, or null.</param>
/// <param name="Options">The answers to pick from; empty when any text is an answer.</param>
/// <param name="TakesText">True when the person may answer with a text of their own.</param>
/// <param name="Recommended">The answer the asker recommends, or null.</param>
/// <param name="Tradeoff">What the recommended answer costs, or null.</param>
/// <param name="Proof">The links and references behind the question, as the asker gave them.</param>
/// <param name="Log">The app route of the raw log ('workflow-run/&lt;run&gt;'), never its text; null when there is none.</param>
/// <param name="Default">What is answered when nobody does by <paramref name="ExpiresAt"/>, or null.</param>
/// <param name="ExpiresAt">When the question stops waiting, or null for never.</param>
/// <param name="Target">What an answer goes to.</param>
/// <param name="Effects">What each action that applies now would do.</param>
/// <param name="Expect">The versions to send back with an act, so a decision that moved is refused.</param>
/// <param name="CannotAnswer">Why accept and choose don't apply, or null when they do.</param>
/// <param name="Clarification">The last clarification a person asked for on this question, or null.</param>
public sealed record HomeAsk(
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
    HomeAskTarget Target,
    IReadOnlyList<HomeAskEffect> Effects,
    HomeAskExpect Expect,
    string? CannotAnswer,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] HomeClarification? Clarification = null);
