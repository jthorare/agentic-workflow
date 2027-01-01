namespace Aw.Sindri.Ui.Phone.Intents;

/// <summary>One visual card snippet returned alongside a spoken intent answer. All text is scrubbed via <see cref="Redaction.IRedactor"/>.</summary>
/// <param name="Id">The item, PR, or card identifier.</param>
/// <param name="Title">Scrubbed work title (D5 unredacted while unlocked).</param>
/// <param name="Subtitle">Optional scrubbed context line.</param>
/// <param name="Status">Optional short status badge (e.g. column name or CI state).</param>
public sealed record IntentSnippetItem(
    string Id,
    string Title,
    string? Subtitle = null,
    string? Status = null);
