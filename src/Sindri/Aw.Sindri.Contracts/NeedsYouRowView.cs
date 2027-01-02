namespace Aw.Sindri.Contracts;

/// <summary>One row of GET /sindri/needs-you (API P4): what waits on the human, in the API's order.</summary>
/// <param name="Id">The row's id: "decision:DEC-…", "failure:service:name", "profile:drift".</param>
/// <param name="Kind">The row's kind (decision, failure, profile).</param>
/// <param name="Label">The served label ("decision · re-scope").</param>
/// <param name="Subject">What it is about; null for a profile row before its owner decision.</param>
/// <param name="Item">The item the row names, when it names one.</param>
/// <param name="Title">The row's title.</param>
/// <param name="Reason">The served reason sentence.</param>
/// <param name="Repo">The repo tag, when there is one.</param>
/// <param name="Urgency">"pulse", "colour" or "calm".</param>
/// <param name="Since">When it began waiting.</param>
/// <param name="RecordedOnly">True when the answer is only recorded now.</param>
/// <param name="Notice">The served recorded-only sentence.</param>
/// <param name="AnswerKind">What the answer takes; null on every P4 row.</param>
/// <param name="PrimaryAction">The catalog id of the primary action, or null for a failure of a service this build does not have.</param>
/// <param name="Actions">The catalog ids of every action.</param>
/// <param name="Cli">The one command to copy.</param>
/// <param name="Chip">The served chip (U3'-API-9); null until the API serves one.</param>
/// <param name="Open">The one place the owner acts on the row (q65); the API always serves it, null only for a body from before it.</param>
/// <param name="HighRisk">Whether a phone asks for Face ID before a yes, for display only: the server checks itself. Null means unknown and counts as high.</param>
/// <param name="Choices">The answers a workflow's question offers, in order; null when it offers none that can be sent back and on every other row. A choice has no length limit and may have line breaks.</param>
/// <param name="TakesText">True when a workflow's question also takes a text of the person's own.</param>
/// <param name="Ask">The version of the question shown, sent back with the answer; null on every other row.</param>
/// <param name="Decision">The decision a decision row asks, served with the row (#2789); null on every other row and once it is no longer pending.</param>
public sealed record NeedsYouRowView(
    string Id,
    string Kind,
    string Label,
    SubjectRefView? Subject,
    string? Item,
    string Title,
    string Reason,
    string? Repo,
    string Urgency,
    DateTimeOffset Since,
    bool RecordedOnly,
    string? Notice,
    string? AnswerKind,
    string? PrimaryAction,
    IReadOnlyList<string> Actions,
    string Cli,
    StateChip? Chip = null,
    NeedsYouOpenView? Open = null,
    bool? HighRisk = null,
    IReadOnlyList<string>? Choices = null,
    bool TakesText = false,
    long? Ask = null,
    NeedsYouDecisionView? Decision = null);
